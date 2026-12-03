"""Deterministic addition of the backend reference library from checked sources."""
from collections import defaultdict
from pathlib import Path
import hashlib
import json
import re

from BackendLibraryCatalog import CONCEPTS, SECTIONS, REPARENT, PROJECTS

ROOT = Path(__file__).resolve().parents[1]
SNAPSHOT = ROOT / 'scripts/content/backend-library/sources.json'


def description(concept, native, locale):
    """Use source prose for metadata too; do not invent a replacement article."""
    paragraphs = [b['text'] for b in native.get('blocks', []) if b['kind'] == 'paragraph' and len(b['text']) > 60]
    if not paragraphs: return concept[locale]
    words = {word.lower() for word in re.findall(r'[\w]+', concept[locale]) if len(word) > 3}
    selected = max(paragraphs, key=lambda text: sum(word in text.lower() for word in words))
    # Preserve source wording, using a sentence boundary where one is available.
    sentence = re.split(r'(?<=[.!?])\s+', selected)[0]
    return sentence if len(sentence) <= 700 else sentence[:697].rsplit(' ', 1)[0] + '…'


def extend(nodes, packs, labels):
    if not SNAPSHOT.exists():
        raise SystemExit('Missing checked source snapshot. Run Fetch-BackendLibrary.py --refresh explicitly.')
    sources = json.loads(SNAPSHOT.read_text(encoding='utf-8'))
    for node in nodes:
        if node['key'] in REPARENT: node['parent'] = REPARENT[node['key']]
        if node['key'] == 'csharp-50-data':
            node.update(name='Data integrity', description='Relational database constraints.')
            labels[node['key']] = dict(en=dict(name='Data integrity', description='Relational database constraints.'),
                                        ru=dict(name='Целостность данных', description='Ограничения реляционной базы данных.'))
    for section in SECTIONS:
        nodes.append(dict(key=section['key'], name=section['en'], description=section['en'],
                          parent=section['parent'], prerequisites=[], kind='section'))
        labels[section['key']] = {locale: dict(name=section[locale], description=section[locale]) for locale in ['en', 'ru']}

    by_source = defaultdict(list)
    for concept in CONCEPTS:
        source_key = concept['source'].split('#')[0]
        by_source[source_key].append(concept)
        native = sources[source_key]['localizations']
        descriptions = {locale: description(concept, native[locale], locale) for locale in ['en', 'ru']}
        nodes.append(dict(key=concept['key'], name=concept['en'], description=descriptions['en'], parent=concept['parent'],
                          prerequisites=concept['prerequisites'], kind='concept'))
        labels[concept['key']] = {locale: dict(name=concept[locale], description=descriptions[locale]) for locale in ['en', 'ru']}

    associations, gaps, register = [], [], []
    for key, concepts in sorted(by_source.items()):
        source = sources[key]
        primary = concepts[0]
        material_key = 'backend-source:' + key
        localizations = {}
        for locale in ['en', 'ru']:
            native = source['localizations'][locale]
            localizations[locale] = {k: v for k, v in native.items() if k not in ['blocks', 'links']}
            if native['status'] not in ['imported', 'external']:
                for concept in concepts:
                    gaps.append(dict(conceptKey=concept['key'], locale=locale, reason=native['reason']))
                continue
            russian = locale == 'ru'
            reference_title = native['title']
            lesson = [dict(kind='heading', text=reference_title)]
            if native['status'] == 'imported':
                lesson += native['blocks']
                attribution = (f"Источник: {source['provider']}. Лицензия {source['license']}. "
                               'Выдержка из отдельно загруженного русского материала. Форматирование преобразовано; изображения опущены. Полный материал доступен по ссылке.'
                               if russian else
                               f"Source: {source['provider']}. Licence: {source['license']}. "
                               'Excerpt from the separately retrieved English source. Formatting converted; images omitted. The complete article is linked below.')
            else:
                attribution = (f"Материал на сайте {source['provider']}. Текст статьи доступен по ссылке на источник."
                               if russian else f"Reading on {source['provider']}. Open the source link for the article text.")
            # Source prose supplies the card summary; attribution remains in the
            # article before its references. External entries state their action.
            lesson.append(dict(kind='paragraph', text=attribution))
            lesson.append(dict(kind='heading', text='Источники' if russian else 'Sources'))
            refs = []
            metanit = source.get('metanitCheck')
            if russian and metanit and metanit['status'] == 'external':
                refs.append(dict(title='Metanit — ' + metanit['title'], url=metanit['url'], checkedOn=metanit['checkedOn']))
            refs.append(dict(title=reference_title, url=native['url'], checkedOn=native['checkedOn']))
            for i, ref in enumerate(refs):
                lesson.append(dict(kind='link', text=ref['title'], url=ref['url']))
            if source.get('licenseUrl'):
                lesson.append(dict(kind='link', text=source['license'], url=source['licenseUrl']))
            for link in native.get('links', []):
                lesson.append(dict(kind='link', text=link['text'], url=link['url']))
            pack_key = 'backend-reading-' + key + '-' + locale
            packs.append(dict(key=pack_key, revision=native.get('revision', 1), title=reference_title, locale=locale,
                              conceptKey=primary['key'], conceptName=primary['en'], description=primary[locale],
                              lesson=lesson, references=[dict(key=f'source-{i+1}', title=ref['title'][:240], url=ref['url'],
                                  section=reference_title, sourceVersion=f"{source['provider']}; {source['license']}; source snapshot",
                                  checkedOn=ref['checkedOn'], summary=attribution) for i, ref in enumerate(refs)],
                              scenarios=[], difficulty='Intermediate', materialKey=material_key))
            associations.append(dict(packKey=pack_key, conceptKeys=[c['key'] for c in concepts]))
        for concept in concepts:
            register.append(dict(conceptKey=concept['key'], name=concept['en'], russianName=concept['ru'],
                                 parent=concept['parent'], sourceKey=key,
                                 origin='project-context' if concept['evidence'] else 'common-addition',
                                 projectEvidence=[PROJECTS[p] for p in concept['evidence']],
                                 sourceScope='Linked article; concepts share one material rather than duplicate the source text.',
                                 localizations=localizations, metanit=source.get('metanitCheck'),
                                 license=source['license'], licenseUrl=source.get('licenseUrl')))
    return associations, gaps, register


def report(register, nodes, packs):
    source_keys = {r['sourceKey'] for r in register}
    rows = ['# Backend reference library — source register', '',
            'Generated from the checked source snapshot; ordinary builds make no network requests.', '',
            f"{sum(n['kind']=='concept' for n in nodes)} concepts; {len(packs)} localizations; {len(source_keys)} new source articles.", '',
            '## Scope and evidence', '',
            'Backend and infrastructure only. Oracle, Raft, frontend, mobile, exercises and agent changes are excluded. '
            'Project context records audited subsystem paths and their supporting foundations, not a claim that every surrounding technology is implemented there. '
            'Common additions are marked explicitly. Existing 80 materials retain their exact definitions.', '',
            'One source article can be associated with several concepts. Native RU/EN pages are fetched and checked independently. '
            'Imported passages preserve source wording; formatting changes, omitted images and the full source are disclosed in the reader. '
            'Reference-only entries link to external articles and do not impersonate imported articles.', '',
            '## Source gaps', '',
            '| Source | Language | Status | Concepts |', '|---|---|---|---|']
    for source_key in sorted(source_keys):
        related = [r for r in register if r['sourceKey'] == source_key]
        for locale, native in related[0]['localizations'].items():
            if native['status'] == 'imported': continue
            reason = native.get('reason', 'External source link; article body is not reproduced in the app.')
            rows.append(f"| {source_key} | {locale} | {native['status']}: {reason} | {', '.join(r['name'] for r in related)} |")
    rows += ['', '## Concept coverage', '', '| Key | Concept / Концепт | Origin | RU / EN | Source |', '|---|---|---|---|---|']
    for row in register:
        statuses = ' / '.join(row['localizations'][locale]['status'] for locale in ['ru','en'])
        links = ' · '.join(f"[{locale}]({native['url']})" for locale, native in row['localizations'].items() if native.get('url'))
        rows.append(f"| `{row['conceptKey']}` | {row['name']} / {row['russianName']} | {row['origin']} | {statuses} | {links} |")
    return '\n'.join(rows) + '\n'
