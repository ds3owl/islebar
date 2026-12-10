# Builds the how-to guide pages from one template:
#   docs/_site/guide.html + docs/_site/guides/<lang>.json  →  docs/guide/<slug>/index.html (English),
#   docs/ko/guide/<slug>/index.html, docs/zh-tw/guide/<slug>/index.html
# and adds them to docs/sitemap.xml (run it after build-site.py, which rewrites the sitemap).
# Guides are titled by the problem people search for, never by other apps' names (owner 12-07).
#   python scripts/build-guides.py            → into docs/
#   python scripts/build-guides.py --preview  → into a folder you give, with media from the live site (for a look before publishing)
import json, os, re, sys, html

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DOCS = os.path.join(ROOT, 'docs')
SITE = 'https://ds3owl.github.io/islebar/'
# code (i18n file, media folder), url path of the language's home, html lang / hreflang, og locale, name
LANGS = [
    ('en', '', 'en', 'en_US', 'English'),
    ('ko', 'ko/', 'ko', 'ko_KR', '한국어'),
    ('zht', 'zh-tw/', 'zh-Hant', 'zh_TW', '繁體中文'),
]
with open(os.path.join(ROOT, 'CHANGELOG.md'), encoding='utf-8') as _f:
    VERSION, RELEASED = re.search(r'^## (\d+\.\d+\.\d+) \((\d{4}-\d\d-\d\d)\)', _f.read(), re.M).groups()


def load(code):
    with open(os.path.join(DOCS, '_site', 'guides', code + '.json'), encoding='utf-8') as f:
        return json.load(f)


def site_text(code):
    # footer lines come from the main page's own strings, so they never drift apart
    with open(os.path.join(DOCS, '_site', 'i18n', code + '.json'), encoding='utf-8') as f:
        return json.load(f)


def media(code, name, theme, media_root):
    own = os.path.join(DOCS, 'media', code, f'{name}-{theme}.webp')
    rel = f'media/{code}/{name}-{theme}.webp' if code != 'en' and os.path.exists(own) else f'media/{name}-{theme}.webp'
    return media_root + rel


def picture(code, media_root, name, w, h, alt):
    return (f'<picture><source media="(prefers-color-scheme: dark)" srcset="{media(code, name, "dark", media_root)}">'
            f'<img src="{media(code, name, "light", media_root)}" alt="{html.escape(alt)}" loading="lazy" width="{w}" height="{h}"></picture>')


def page_path(lang_path, slug):
    return f'{lang_path}guide/{slug}/'


def build(code, lang_path, lang, locale, out_docs, media_root_abs):
    t, s = load(code), site_text(code)
    with open(os.path.join(DOCS, '_site', 'guide.html'), encoding='utf-8') as f:
        template = f.read()
    with open(os.path.join(DOCS, '_site', 'style.css.html'), encoding='utf-8') as f:
        style = f.read()
    outs = []
    for g in t['guides']:
        path = page_path(lang_path, g['slug'])
        root = '../' * path.count('/')
        media_root = media_root_abs or root
        body = re.sub(r'\{\{pic:(\w+):(\d+):(\d+):([^}]+)\}\}', lambda m: picture(code, media_root, m[1], m[2], m[3], m[4]), g['body'])
        faq = '\n'.join(f'    <h3>{q}</h3><p>{a}</p>' for q, a in g['faq'])
        faq_html = f'  <section class="faq">\n    <h2>{s["faq_title"]}</h2>\n{faq}\n  </section>'
        more = '\n'.join(f'      <li><a href="{root}{page_path(lang_path, o["slug"])}">{o["link"]}</a></li>'
                         for o in t['guides'] if o['slug'] != g['slug'])
        # the same guide in the other languages; every guide exists in all three
        hreflang = '\n'.join(f'<link rel="alternate" hreflang="{l}" href="{SITE}{page_path(p, g["slug"])}">' for _, p, l, _, _ in LANGS)
        hreflang += f'\n<link rel="alternate" hreflang="x-default" href="{SITE}{page_path("", g["slug"])}">'
        links = ' · '.join((f'<b>{n}</b>' if c == code else f'<a href="{root}{page_path(p, g["slug"])}" hreflang="{l}">{n}</a>')
                           for c, p, l, _, n in LANGS)
        strip = lambda x: re.sub(r'<[^>]+>', '', x)
        ld_article = json.dumps({
            '@context': 'https://schema.org', '@type': 'TechArticle', 'headline': strip(g['h1']), 'description': g['description'],
            'inLanguage': lang, 'url': SITE + path, 'image': SITE + 'media/og.png', 'dateModified': RELEASED,
            'author': {'@type': 'Person', 'name': 'ds3owl', 'url': 'https://ds3owl.github.io/'},
            'about': {'@type': 'SoftwareApplication', 'name': 'IsleBar', 'operatingSystem': 'Windows 11',
                      'applicationCategory': 'UtilitiesApplication', 'url': SITE + lang_path, 'softwareVersion': VERSION,
                      'offers': {'@type': 'Offer', 'price': '0', 'priceCurrency': 'USD'}},
        }, ensure_ascii=False, indent=2)
        ld_crumbs = json.dumps({
            '@context': 'https://schema.org', '@type': 'BreadcrumbList', 'itemListElement': [
                {'@type': 'ListItem', 'position': 1, 'name': 'IsleBar', 'item': SITE + lang_path},
                {'@type': 'ListItem', 'position': 2, 'name': strip(g['h1']), 'item': SITE + path}]},
            ensure_ascii=False, indent=2)
        values = {**t, 'title': g['title'], 'description': html.escape(g['description'], quote=True), 'h1': g['h1'], 'lede': g['lede'], 'answer': g.get('answer', ''),
                  'body': body, 'faq_html': faq_html, 'more': more, 'html_lang': lang, 'og_locale': locale,
                  'canonical': SITE + path, 'hreflang': hreflang, 'lang_links': links, 'home': root + lang_path,
                  'ld_article': ld_article, 'ld_crumbs': ld_crumbs, 'style': style,
                  'footer_unofficial': s['footer_unofficial'], 'footer_trademarks': s['footer_trademarks']}
        out = re.sub(r'\{\{(\w+)\}\}', lambda m: str(values[m[1]]), template)
        dest = os.path.join(out_docs, path, 'index.html')
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, 'w', encoding='utf-8', newline='\n') as f:
            f.write(out)
        outs.append(dest)
    return outs


def guide_urls():
    urls = []
    for slug in [g['slug'] for g in load('en')['guides']]:
        alts = [(l, SITE + page_path(p, slug)) for _, p, l, _, _ in LANGS]
        for _, p, _, _, _ in LANGS:
            urls.append((SITE + page_path(p, slug), alts))
    return urls


def add_to_sitemap(out_docs):
    p = os.path.join(out_docs, 'sitemap.xml')
    with open(p, encoding='utf-8') as f:
        xml = f.read()
    # drop guide entries from an earlier run, then add them all again before </urlset>
    xml = re.sub(r'  <url><loc>' + re.escape(SITE) + r'(?:[a-z-]+/)?guide/.*?</url>\n', '', xml, flags=re.S)
    block = ''
    for loc, alts in guide_urls():
        block += f'  <url><loc>{loc}</loc><lastmod>{RELEASED}</lastmod>\n'
        block += ''.join(f'    <xhtml:link rel="alternate" hreflang="{l}" href="{u}"/>\n' for l, u in alts)
        block += '  </url>\n'
    xml = xml.replace('</urlset>', block + '</urlset>')
    with open(p, 'w', encoding='utf-8', newline='\n') as f:
        f.write(xml)


def home_links(code):
    """The 'Guides' list for a language's home page (build-site.py puts it before the questions); empty for other languages."""
    if not os.path.exists(os.path.join(DOCS, '_site', 'guides', code + '.json')):
        return ''
    t = load(code)
    # relative to the home page, which sits in the language's own folder
    items = '\n'.join(f'      <li><a href="{page_path("", g["slug"])}">{g["link"]}</a></li>' for g in t['guides'])
    return (f'  <section class="faq guides">\n    <h2 class="big">{t["home_guides_title"]}</h2>\n    <ul>\n{items}\n    </ul>\n  </section>\n')


if __name__ == '__main__':
    preview = '--preview' in sys.argv
    out_docs = sys.argv[sys.argv.index('--preview') + 1] if preview else DOCS
    for code, p, lang, locale, _ in LANGS:
        for o in build(code, p, lang, locale, out_docs, SITE if preview else None):
            print(o)
    if os.path.exists(os.path.join(out_docs, 'sitemap.xml')):
        add_to_sitemap(out_docs)
        print('sitemap:', len(guide_urls()), 'guide pages')
