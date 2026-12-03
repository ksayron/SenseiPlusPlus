"""One-time owner-authorized retirement. Defaults to a read-only dependency report.

Uses the existing local PostgreSQL connection. --database selects an isolated
rehearsal database; --apply performs the reported reset in one transaction.
Accounts, authentication and developer settings are outside the deletion cohort.
Requires the already-installed psycopg package; no services are provisioned.
"""
from pathlib import Path
import argparse
import json
import os
import psycopg
from psycopg import sql

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument('--database')
parser.add_argument('--apply', action='store_true')
parser.add_argument('--report', default='.tmp/learning-refresh/reset-report.json')
args = parser.parse_args()
env = {}
for line in (ROOT / '.env').read_text(encoding='utf-8-sig').splitlines():
    if '=' in line and not line.lstrip().startswith('#'):
        key, value = line.split('=', 1)
        env[key.strip()] = value.strip().strip('\"\'')
env.update(os.environ)
connection = psycopg.connect(host='127.0.0.1', port=env.get('SENSEI_POSTGRES_PORT', '5432'),
    dbname=args.database or env.get('SENSEI_POSTGRES_DB', 'sensei'), user=env.get('SENSEI_POSTGRES_USER', 'sensei'),
    password=env.get('SENSEI_POSTGRES_PASSWORD', 'sensei_local_dev'), connect_timeout=10)
keys = json.loads((ROOT / 'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/retired-keys.json').read_text(encoding='utf-8'))
qname = lambda table: sql.SQL('.').join(map(sql.Identifier, table))

with connection:
    connection.execute("select pg_advisory_xact_lock(hashtextextended('learning:curated-catalogue', 0))")
    retired = connection.execute('select id from learning.concepts where key=any(%s)', (keys,)).fetchall()
    retired = {row[0] for row in retired}
    tables = {}
    for schema, table, column in connection.execute("select table_schema,table_name,column_name from information_schema.columns where table_schema in ('learning','evidence') or (table_schema='administration' and table_name='authoring_drafts')"):
        tables.setdefault((schema, table), set()).add(column)
    tables = {table: cols for table, cols in tables.items() if 'id' in cols or 'Id' in cols}
    ids = {table: set() for table in tables}
    pk = lambda table: 'id' if 'id' in tables[table] else 'Id'
    for table, columns in tables.items():
        # Settings survive; observations and per-concept learning records do not.
        if table[1] in ('concepts', 'developer_focus', 'offline_devices'): continue
        for column in ('concept_id', 'primary_concept_id'):
            if column in columns:
                rows = connection.execute(sql.SQL('select {} from {} where {}=any(%s)').format(sql.Identifier(pk(table)), qname(table), sql.Identifier(column)), (list(retired),)).fetchall()
                ids[table].update(row[0] for row in rows)
        if retired and table[1] in ('code_quiz_assessments','knowledge_changes','offline_pack_grants','sync_changes','sync_heads','authoring_drafts'):
            rows = connection.execute(sql.SQL('select {} from {} t where to_jsonb(t)::text ilike any(%s)').format(sql.Identifier(pk(table)), qname(table)), ([f'%{value}%' for value in retired],)).fetchall()
            ids[table].update(row[0] for row in rows)

    # FK metadata is the authority for dependency order, including composite owner keys.
    foreign = connection.execute("""select ns.nspname,c.relname,pns.nspname,p.relname,
        array(select a.attname from unnest(f.conkey) with ordinality k(n,pos) join pg_attribute a on a.attrelid=f.conrelid and a.attnum=k.n order by k.pos),
        array(select a.attname from unnest(f.confkey) with ordinality k(n,pos) join pg_attribute a on a.attrelid=f.confrelid and a.attnum=k.n order by k.pos)
        from pg_constraint f join pg_class c on c.oid=f.conrelid join pg_namespace ns on ns.oid=c.relnamespace
        join pg_class p on p.oid=f.confrelid join pg_namespace pns on pns.oid=p.relnamespace where f.contype='f'""").fetchall()
    def upward(child, parent, column, only_empty=False):
        if child not in ids or parent not in ids or not ids[child]: return False
        query = sql.SQL('select distinct p.{} from {} p join {} c on c.{}=p.{} where c.{}=any(%s)').format(sql.Identifier(pk(parent)),qname(parent),qname(child),sql.Identifier(column),sql.Identifier(pk(parent)),sql.Identifier(pk(child)))
        candidates = {r[0] for r in connection.execute(query,(list(ids[child]),))}
        if only_empty:
            candidates = {value for value in candidates if not connection.execute(sql.SQL('select 1 from {} where {}=%s and not ({}=any(%s)) limit 1').format(qname(child),sql.Identifier(column),sql.Identifier(pk(child))), (value,list(ids[child]))).fetchone()}
        old = len(ids[parent]); ids[parent].update(candidates); return len(ids[parent])!=old
    changed = True
    while changed:
        changed = False
        relations = ('learning','concept_relations')
        if relations in ids:
            old=len(ids[relations])
            ids[relations].update(row[0] for row in connection.execute('select id from learning.concept_relations where source_id=any(%s) or target_id=any(%s)',(list(retired),list(retired))))
            changed |= old!=len(ids[relations])
        receipts=('learning','operation_receipts')
        if receipts in ids:
            targets=set().union(*ids.values())
            if targets:
                old=len(ids[receipts])
                ids[receipts].update(row[0] for row in connection.execute('select id from learning.operation_receipts where target_id=any(%s) or outcome_id=any(%s)',(list(targets),list(targets))))
                changed |= old!=len(ids[receipts])
        for child_schema,child_name,parent_schema,parent_name,child_cols,parent_cols in foreign:
            child=(child_schema,child_name);parent=(parent_schema,parent_name)
            if child not in ids or parent not in ids or not ids[parent]: continue
            join = sql.SQL(' and ').join(sql.SQL('c.{}=p.{}').format(sql.Identifier(a),sql.Identifier(b)) for a,b in zip(child_cols,parent_cols))
            rows = connection.execute(sql.SQL('select c.{} from {} c join {} p on {} where p.{}=any(%s)').format(sql.Identifier(pk(child)),qname(child),qname(parent),join,sql.Identifier(pk(parent))), (list(ids[parent]),)).fetchall()
            old=len(ids[child]);ids[child].update(row[0] for row in rows);changed |= old!=len(ids[child])
        for child,parent,column,empty in [
            (('learning','session_items'),('learning','sessions'),'session_id',True),
            (('learning','roadmap_stages'),('learning','roadmap_versions'),'roadmap_version_id',True),
            (('learning','goal_concepts'),('learning','goals'),'goal_id',True),
            (('learning','exercise_versions'),('learning','exercise_families'),'family_id',True),
            (('evidence','code_quiz_contributions'),('evidence','code_quiz_assessments'),'assessment_id',False)]:
            changed |= upward(child,parent,column,empty)
    report = {'database':connection.info.dbname,'mode':'apply' if args.apply else 'dry-run','retiredConcepts':len(retired),
              'retiredConceptIds': sorted(map(str,retired)),
              'rows':{'.'.join(t):len(values) for t,values in ids.items() if values}}
    # Preserve account and settings rows byte-for-byte, not merely their counts.
    protected = [(schema,table) for schema,table in connection.execute("select schemaname,tablename from pg_tables where schemaname !~ '^pg_' and schemaname not in ('information_schema','learning','evidence') and not (schemaname='administration' and tablename='authoring_drafts')")]
    protected.append(('learning','developer_focus'))
    def fingerprint(table):
        return connection.execute(sql.SQL("select md5(coalesce(string_agg(row_json,'' order by row_json),'')) from (select to_jsonb(t)::text row_json from {} t) q").format(qname(table))).fetchone()[0]
    before = {'.'.join(t):fingerprint(t) for t in protected}
    if args.apply:
        # Curated DELETE guards are disabled only on the scoped tables, in this
        # transaction; FK/constraint triggers stay enabled. Rollback restores DDL.
        selected = {t for t,v in ids.items() if v}
        for table in selected:
            connection.execute(sql.SQL('alter table {} disable trigger user').format(qname(table)))
        order=[];visiting=set();done=set()
        def visit(table):
            if table in done:return
            if table in visiting:raise RuntimeError('Unexpected cross-table FK cycle; reset was rolled back')
            visiting.add(table)
            for cs,cn,ps,pn,_,_ in foreign:
                child=(cs,cn);parent=(ps,pn)
                if child==table and parent in selected and parent!=table:visit(parent)
            visiting.remove(table);done.add(table);order.append(table)
        for table in sorted(selected):visit(table)
        for table in reversed(order):
            connection.execute(sql.SQL('delete from {} where {}=any(%s)').format(qname(table),sql.Identifier(pk(table))), (list(ids[table]),))
        for table in selected:
            connection.execute(sql.SQL('alter table {} enable trigger user').format(qname(table)))
        connection.execute("update learning.concepts set is_active=false,name='Retired curriculum topic',description='Retired during the 2026-12-02 reading-library reset.',version=version+1 where id=any(%s) and (is_active or name<>'Retired curriculum topic' or description<>'Retired during the 2026-12-02 reading-library reset.')", (list(retired),))
        after = {'.'.join(t):fingerprint(t) for t in protected}
        if before!=after:raise RuntimeError('Unrelated account/settings data changed; reset was rolled back')
        report['protectedDataUnchanged']=True
        report['protectedTablesChecked']=len(protected)
        report['publicationGuardsEnabled']=not connection.execute("select 1 from pg_trigger t join pg_class c on c.oid=t.tgrelid join pg_namespace n on n.oid=c.relnamespace where n.nspname in ('learning','evidence') and not t.tgisinternal and t.tgenabled='D'").fetchone()
        if not report['publicationGuardsEnabled']:raise RuntimeError('Publication guard was not restored')
    output=ROOT/args.report;output.parent.mkdir(parents=True,exist_ok=True);output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
connection.close()
