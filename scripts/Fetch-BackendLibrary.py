"""Fetch native-language sources into a reviewable, offline-build snapshot.

Network is explicit: python scripts/Fetch-BackendLibrary.py --refresh
Install authoring dependencies with pip install -r scripts/reading-requirements.txt.
Ordinary curriculum builds never fetch, translate or regenerate source prose.
"""
from concurrent.futures import ThreadPoolExecutor, as_completed
from datetime import datetime, timezone
from hashlib import sha256
from pathlib import Path
from urllib.parse import urljoin, urlsplit
import argparse
import json
import re
import time

from bs4 import BeautifulSoup
import requests
from BackendLibraryCatalog import CONCEPTS
from BackendLibrarySources import SOURCES

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'scripts/content/backend-library/sources.json'
CACHE = ROOT / '.tmp/backend-library/http'
MAX_CHARACTERS = 18000


def plain(tag):
    return re.sub(r'\s+', ' ', tag.get_text(' ', strip=True)).strip()


def blocks_from(article, base):
    """Keep source prose, lists, examples and caveats; remove site chrome only."""
    result = []
    for element in article.find_all(['h2', 'h3', 'h4', 'p', 'pre', 'ul', 'ol', 'table']):
        if element.find_parent(['pre', 'ul', 'ol', 'table']): continue
        if element.find_parent(attrs={'class': re.compile('feedback|metadata|contributors|moniker|buttons')}):
            # Moniker content is not site chrome; see filtering below instead.
            if not element.find_parent(attrs={'class': re.compile('moniker')}): continue
        value = plain(element)
        if not value: continue
        if element.name.startswith('h'):
            if element.get('id') in ['ms--in-this-article', 'see-also', 'next-steps', 'feedback', 'ms--feedback', 'additional-resources', 'whats-next']:
                break
            result.append(dict(kind='heading', text=value))
        elif element.name == 'pre':
            code = element.find('code') or element
            classes = ' '.join(code.get('class', []))
            language = next(iter(re.findall(r'(?:lang|language)-(\w+)', classes)), 'text')
            result.append(dict(kind='code', text=code.get_text().strip(), language=language))
        elif element.name in ['ul', 'ol']:
            items = [plain(item) for item in element.find_all('li', recursive=False)]
            if items: result.append(dict(kind='list', items=items))
        elif element.name == 'table':
            rows = [' | '.join(plain(cell) for cell in row.find_all(['th', 'td'])) for row in element.find_all('tr')]
            if rows: result.append(dict(kind='code', text='\n'.join(rows), language='text'))
        else:
            # Inline formatting becomes plain text; source hyperlinks are retained below.
            result.append(dict(kind='paragraph', text=value))
    # Excerpts end at a block boundary, never halfway through code or a warning.
    selected, used = [], 0
    for block in result:
        length = len(json.dumps(block, ensure_ascii=False))
        if selected and used + length > MAX_CHARACTERS: break
        selected.append(block); used += length
    links = []
    for a in article.select('a[href]'):
        url = urljoin(base, a['href'])
        text = plain(a)
        if url.startswith('https://') and text and (url, text) not in links:
            links.append((url, text))
    return selected, len(selected) < len(result), links[:12]


def fetch(url, locale, provider, licensed):
    if not url: return dict(status='missing', reason='No native-language source identified.')
    key = sha256(url.encode()).hexdigest()
    file = CACHE / (key + '.json')
    if file.exists(): data = json.loads(file.read_text(encoding='utf-8'))
    else:
        for attempt in range(2):
            try:
                r = requests.get(url, timeout=(8, 22), headers={'User-Agent': 'SenseiCurriculumSourceCheck/1.0'})
                r.raise_for_status()
                data = dict(url=r.url, text=r.content.decode('utf-8', errors='strict'))
                file.write_text(json.dumps(data, ensure_ascii=False), encoding='utf-8')
                break
            except (requests.RequestException, UnicodeError) as error:
                if attempt:
                    status = f'HTTP {error.response.status_code}' if isinstance(error, requests.HTTPError) and error.response is not None else type(error).__name__
                    return dict(status='unavailable', requestedUrl=url, reason=status + ': source request failed')
                time.sleep(.3)
    soup = BeautifulSoup(data['text'], 'html.parser')
    for tag in soup.select('script,style,nav,footer,.feedback-section,.theme-doc-footer'): tag.decompose()
    # Learn contains multiple .content elements; the first one is only its title.
    if 'learn.microsoft.com' in data['url']:
        candidates = soup.select('main .content')
        article = max(candidates, key=lambda x: len(x.get_text()), default=None)
    elif 'kubernetes.io' in data['url']:
        article = soup.select_one('.td-content')
    else:
        article = soup.select_one('article') or soup.select_one('.docContent') or soup.select_one('main') or soup.body
    if article is None: return dict(status='unavailable', requestedUrl=url, reason='Article body not found.')
    title_tag = soup.select_one('h1') or soup.title
    title = plain(title_tag)[:240] if title_tag else provider
    text = article.get_text(' ', strip=True)
    cyrillic = len(re.findall('[А-Яа-яЁё]', text))
    if locale == 'ru' and (cyrillic < 40 or cyrillic / max(len(text), 1) < .04):
        return dict(status='missing', requestedUrl=url, url=data['url'], reason='Russian URL did not supply a Russian article.')
    language = (soup.html.get('lang', '') if soup.html else '').lower()
    if locale == 'en' and language.startswith('ru'):
        return dict(status='missing', requestedUrl=url, reason='English URL returned a Russian article.')
    result = dict(status='imported' if licensed else 'external', requestedUrl=url, url=data['url'],
                  title=title, locale=locale, checkedOn=datetime.now(timezone.utc).date().isoformat(),
                  contentSha256=sha256(data['text'].encode()).hexdigest())
    if licensed:
        body, excerpt, links = blocks_from(article, data['url'])
        if not any(b['kind'] == 'paragraph' for b in body):
            return dict(status='unavailable', requestedUrl=url, reason='No importable source paragraphs.')
        result.update(blocks=body, excerpt=excerpt, links=[dict(url=u, text=t) for u, t in links])
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--refresh', action='store_true', required=True)
    parser.add_argument('--retry-failed', action='store_true', help='Keep checked sources and retry only missing/unavailable sources.')
    args = parser.parse_args()
    CACHE.mkdir(parents=True, exist_ok=True)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    old = json.loads(OUT.read_text(encoding='utf-8')) if OUT.exists() else {}
    used = sorted({c['source'].split('#')[0] for c in CONCEPTS})
    result = {key: dict(SOURCES[key], localizations={}) for key in used}
    jobs = []
    with ThreadPoolExecutor(max_workers=10) as pool:
        for key in used:
            for locale in ['en', 'ru']:
                previous = old.get(key, {}).get('localizations', {}).get(locale)
                if args.retry_failed and previous and previous['status'] in ['imported', 'external']:
                    result[key]['localizations'][locale] = previous
                else:
                    jobs.append((pool.submit(fetch, SOURCES[key].get(locale), locale, SOURCES[key]['provider'], SOURCES[key]['license'] != 'reference-only'), key, locale))
        mapping = {future: (key, locale) for future, key, locale in jobs}
        for count, future in enumerate(as_completed(mapping), 1):
            key, locale = mapping[future]
            try: result[key]['localizations'][locale] = future.result()
            except Exception as error:
                result[key]['localizations'][locale] = dict(status='unavailable', reason=type(error).__name__)
            if count % 40 == 0: print(f'Checked {count}/{len(jobs)} source localizations', flush=True)
    # Metanit has priority as the Russian reference. This is an actual separately
    # fetched source check, not a fabricated source title or an imported article.
    web = json.loads((OUT.parent/'web-checks.json').read_text(encoding='utf-8'))
    def checked_web(url):
        return dict(status='external', requestedUrl=url, url=url, title=web['pages'][url], locale='ru',
                    checkedOn=web['checkedOn'], verificationMethod=web['verificationMethod'])
    metanit = sorted({s['metanit'] for s in result.values() if s.get('metanit') and s['metanit'] not in web['pages']})
    with ThreadPoolExecutor(max_workers=6) as pool:
        verified = dict(zip(metanit, pool.map(lambda u: fetch(u, 'ru', 'Metanit', False), metanit)))
    for source_key, source in result.items():
        if source.get('metanit'):
            source['metanitCheck'] = checked_web(source['metanit']) if source['metanit'] in web['pages'] else verified[source['metanit']]
        for locale, native in source['localizations'].items():
            url = source.get(locale)
            if url in web['pages'] and native['status'] not in ['imported', 'external']:
                source['localizations'][locale] = checked_web(url)
            native = source['localizations'][locale]
            previous = old.get(source_key, {}).get('localizations', {}).get(locale)
            if previous and previous['status'] in ['imported', 'external']:
                if native['status'] not in ['imported', 'external']:
                    # A transient request failure never deletes a checked article.
                    source['localizations'][locale] = dict(previous, lastFetchFailure=native.get('reason'))
                else:
                    fields = ['status', 'url', 'title', 'blocks', 'links']
                    changed = any(native.get(field) != previous.get(field) for field in fields) or any(
                        source.get(field) != old[source_key].get(field) for field in ['provider', 'license', 'licenseUrl'])
                    native['revision'] = previous.get('revision', 1) + int(changed)
                    if not changed: native['checkedOn'] = previous['checkedOn']
        source['localizations'] = dict(sorted(source['localizations'].items()))
    OUT.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    from collections import Counter
    print(dict(Counter(r['status'] for s in result.values() for r in s['localizations'].values())))


if __name__ == '__main__': main()
