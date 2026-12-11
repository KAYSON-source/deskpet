#!/usr/bin/env python3
"""下载页：用 site/page.html 当模板，按 text/<语言>/site.json 每种语言出一页。

    python3 site/build.py          # 写 site/index.html（中文）、site/en/index.html、site/ko/index.html
    python3 site/build.py --check  # 只检查：三页都是最新的、模板里的键每种语言都有、没有用不到的键

改下载页的字：改 text/<语言>/site.json；改样子：改 site/page.html。改完都要跑一次这个脚本。
"""
import html, json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
TEXT = os.path.join(HERE, "..", "text")
# 语言、页面放哪、切换按钮上的名字（每种语言用它自己的写法）
LANGS = [("zh-Hans", "", "中文"), ("en", "en/", "English"), ("ko", "ko/", "한국어")]


def load(lang):
    with open(os.path.join(TEXT, lang, "site.json"), encoding="utf-8") as f:
        d = json.load(f)
    return {k: v for k, v in d.items() if k.startswith("site.")}


def render(template, lang, folder, tables):
    t = tables[lang]
    root = "../" * folder.count("/")
    art = f"{root}img/" if lang == "zh-Hans" else f"{root}img/{lang}/"
    used = set()

    def langs_html():
        items = []
        for l, f, name in LANGS:
            if l == lang:
                items.append(f'<span lang="{l}" aria-current="true">{name}</span>')
            else:
                items.append(f'<a lang="{l}" hreflang="{l}" href="{root}{f or ("./" if not root else "")}" data-lang="{l}">{name}</a>')
        label = html.escape(t["site.lang.label"]); used.add("site.lang.label")
        return f'<div class="langs" role="group" aria-label="{label}">' + "".join(items) + "</div>"

    def alternates():
        rows = [f'<link rel="alternate" hreflang="{l}" href="{root}{f or "./"}">' for l, f, _ in LANGS]
        return "\n".join(rows)

    def repl(m):
        k = m.group(1)
        if k == "root": return root
        if k == "art": return art
        if k == "langs": return langs_html()
        if k == "alternates": return alternates()
        if k == "redirect": return REDIRECT if lang == "zh-Hans" else REMEMBER
        if k.startswith("list:"):
            key = k[5:]; used.add(key)
            return "\n".join(f"        <li>{x}</li>" for x in t[key])
        if k not in t: raise SystemExit(f"❌ {lang} 缺 {k}")
        used.add(k)
        v = t[k]
        # 属性里（alt、content、title）的字要转义；正文里允许 <b> 这些标签
        return html.escape(v, quote=True) if m.group(0) in ATTR_KEYS else v

    page = re.sub(r"\{\{([^{}]+)\}\}", repl, template)
    return page, used


# 在属性里用的键（不许带标签，要转义引号）
ATTR_KEYS = set()

# 根目录（中文页）：第一次来、没自己选过语言时，按浏览器语言跳到英语或韩语页
REDIRECT = """<script>
  (() => {
    try {
      if (localStorage.getItem('tufty-lang')) return;
      const l = (navigator.languages && navigator.languages[0] || navigator.language || '').toLowerCase();
      if (l.startsWith('zh')) return;
      location.replace(l.startsWith('ko') ? 'ko/' : 'en/');
    } catch (e) {}
  })();
  addEventListener('click', e => { const a = e.target.closest('[data-lang]'); if (a) try { localStorage.setItem('tufty-lang', a.dataset.lang); } catch (_) {} });
</script>"""
# 别的语言页：点切换时记住选的语言（回到中文页时不再自动跳走）
REMEMBER = """<script>
  addEventListener('click', e => { const a = e.target.closest('[data-lang]'); if (a) try { localStorage.setItem('tufty-lang', a.dataset.lang); } catch (_) {} });
</script>"""


def main():
    check = "--check" in sys.argv
    with open(os.path.join(HERE, "page.html"), encoding="utf-8") as f:
        template = f.read()
    for m in re.finditer(r'(content|alt|aria-label|title)="(\{\{[^{}]+\}\})"', template):
        ATTR_KEYS.add(m.group(2))
    tables = {l: load(l) for l, _, _ in LANGS}
    ok = True
    for lang, folder, _ in LANGS:
        page, used = render(template, lang, folder, tables)
        extra = set(tables[lang]) - used - {"site.htmlLang"} - {k for k in tables[lang] if k.startswith("site.art.")}
        if extra:
            print(f"❌ {lang} 有用不到的键：{sorted(extra)}"); ok = False
        missing = set(tables["zh-Hans"]) - set(tables[lang])
        if missing:
            print(f"❌ {lang} 缺：{sorted(missing)}"); ok = False
        if "{{" in page:
            print(f"❌ {lang} 还有没填的空"); ok = False
        if lang == "zh-Hans": used.add("site.htmlLang")
        out = os.path.join(HERE, folder, "index.html")
        if check:
            old = open(out, encoding="utf-8").read() if os.path.exists(out) else ""
            if old != page:
                print(f"❌ {out} 不是最新的：跑一次 python3 site/build.py"); ok = False
        else:
            os.makedirs(os.path.dirname(out), exist_ok=True)
            with open(out, "w", encoding="utf-8") as f:
                f.write(page)
            print(f"✅ {os.path.relpath(out, HERE)}")
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
