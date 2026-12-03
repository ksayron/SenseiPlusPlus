"""Offline semantic/integrity checks for the checked backend source imports."""
from pathlib import Path
from collections import Counter
from hashlib import sha256
from urllib.parse import urlsplit
import json
import re

ROOT = Path(__file__).resolve().parents[1]
READING = ROOT / 'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading'
load = lambda path: json.loads(path.read_text(encoding='utf-8'))
nodes, packs = load(READING/'catalog.json'), load(READING/'packs.json')
associations, gaps = load(READING/'associations.json'), load(READING/'source-gaps.json')
sources = load(ROOT/'scripts/content/backend-library/sources.json')
baseline = load(ROOT/'scripts/content/backend-library/preserved-materials.json')
by_key = {n['key']: n for n in nodes}
definitions = {p['key']: p for p in packs}
assert len(by_key) == len(nodes) and len(definitions) == len(packs), 'Duplicate identity'
for key, fingerprint in baseline.items():
    actual = sha256(json.dumps(definitions[key], ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode()).hexdigest()
    assert fingerprint == actual, 'Existing material changed: ' + key
assert len(baseline) == 80
assert all(not p['scenarios'] for p in packs), 'Unexpected exercise content'
assert sum(n['parent'] is None for n in nodes) == 18
assert all(any(child['parent'] == node['key'] for child in nodes) for node in nodes if node['kind'] == 'section'), 'Empty navigation container would be mistaken for a profile concept'
assert len(nodes) < 1000, 'Existing concept catalogue response limit would be exceeded'
assert not any(re.search(r'(^|-)(oracle|raft|mobile|frontend)(-|$)', key) for key in by_key)

def acyclic(edges):
    visiting, done = set(), set()
    def visit(key):
        assert key not in visiting, 'Graph cycle: ' + key
        if key in done: return
        visiting.add(key)
        for target in edges.get(key, []):
            assert target in by_key, 'Unresolved graph link'
            visit(target)
        visiting.remove(key); done.add(key)
    for key in by_key: visit(key)
acyclic({n['key']: [n['parent']] if n['parent'] else [] for n in nodes})
acyclic({n['key']: n['prerequisites'] for n in nodes})
linked = {link['packKey']: link['conceptKeys'] for link in associations}
for source_key, source in sources.items():
    for locale, native in source['localizations'].items():
        key = f'backend-reading-{source_key}-{locale}'
        if native['status'] not in ['imported', 'external']:
            assert key not in definitions, 'Unavailable source exposed as a material'
            continue
        pack = definitions[key]
        assert all(k in by_key and by_key[k]['kind'] == 'concept' for k in linked[key])
        assert pack['conceptKey'] in linked[key]
        if native['status'] == 'imported':
            assert source['license'] != 'reference-only', 'Unlicensed article import'
            assert pack['lesson'][1:1+len(native['blocks'])] == native['blocks'], 'Source prose changed'
            text = ' '.join(b.get('text', '') for b in native['blocks'])
            if locale == 'ru': assert len(re.findall('[А-Яа-яЁё]', text)) > 40, 'Russian localization contains no Russian prose'
        else:
            assert len([b for b in pack['lesson'] if b['kind'] == 'paragraph']) == 1, 'External reference presented as imported prose'
        for block in pack['lesson']:
            if block['kind'] in ['link', 'image']:
                url = urlsplit(block['url'])
                assert url.scheme == 'https' and not url.username and not url.password
for node in nodes:
    locales = {p['locale'] for p in packs if p['conceptKey'] == node['key'] or node['key'] in linked.get(p['key'], [])}
    missing = {g['locale'] for g in gaps if g['conceptKey'] == node['key']}
    if node['kind'] == 'concept': assert locales | missing == {'en', 'ru'} and not locales & missing, node['key']
    else: assert not locales and not missing
print(json.dumps(dict(concepts=sum(n['kind']=='concept' for n in nodes), sections=sum(n['kind']=='section' for n in nodes),
                      localizations=len(packs), sourceLocalizations=dict(Counter(r['status'] for s in sources.values() for r in s['localizations'].values())),
                      explicitConceptLanguageGaps=len(gaps), preservedMaterials=len(baseline)), indent=2))
