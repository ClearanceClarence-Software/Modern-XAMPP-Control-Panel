"""Builds the website into a folder that GitHub Pages serves.

    python site/build.py            writes _site/
    python site/build.py --out X    writes X/

Needs Python 3.10+ and the "markdown" package (pip install markdown). The Pages workflow runs it on every push
to main; tools\\site.ps1 runs it for a local look.

What comes from where, so nothing is written twice:
  site/pages/*.html       the hand-made pages (home, download, 404)
  site/templates/base.html  the frame around every page
  README.md               the Features page and the reference page are cut from its sections
  docs/guides/*.md        one guide page each
  docs/*.md               translating and code signing
  CHANGELOG.md            the changelog page
  docs/assets/screenshots the pictures, copied as they are
"""

from __future__ import annotations

import argparse
import html
import re
import shutil
from pathlib import Path

import markdown

ROOT = Path(__file__).resolve().parent.parent
SITE = ROOT / "site"
BASE_URL = "https://clearanceclarence-software.github.io/Modern-XAMPP-Control-Panel/"
REPOSITORY_URL = "https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel"

# Markdown files that have a page of their own; links to them are pointed at that page.
DOC_PAGES = {
    "docs/translating.md": "docs/translating/",
    "docs/code-signing.md": "docs/code-signing/",
    "docs/guides/mysql-shutdown-unexpectedly.md": "guides/mysql-shutdown-unexpectedly/",
    "docs/guides/port-80-in-use.md": "guides/port-80-in-use/",
    "docs/guides/change-php-version.md": "guides/change-php-version/",
    "docs/guides/https-on-localhost.md": "guides/https-on-localhost/",
    "CHANGELOG.md": "changelog/",
}

# The order and the one-line pitch of each guide on the guides page and the home page.
GUIDES = [
    ("mysql-shutdown-unexpectedly", "Error: MySQL shutdown unexpectedly.\nThis may be due to a blocked port, missing dependencies…",
     "MySQL shutdown unexpectedly", "Read the real error, then repair the data files without losing your databases."),
    ("port-80-in-use", "Port 80 in use by \"Unable to open process\" with PID 4!\nApache WILL NOT start without the configured ports free!",
     "Port 80 in use by PID 4", "Find what holds the port, stop it, or move Apache somewhere else."),
    ("change-php-version", "Your Composer dependencies require a PHP version \">= 8.4.0\".\nYou are running 8.2.12.",
     "Change the PHP version in XAMPP", "Swap the PHP folder by hand without breaking Apache, php.ini or curl."),
    ("https-on-localhost", "NET::ERR_CERT_AUTHORITY_INVALID\nYour connection is not private",
     "HTTPS for local sites", "A real padlock on myproject.test: a local authority, a certificate, a virtual host."),
]

FEATURE_INTROS = {
    "The panel": "The window you already know how to use, with the rough edges taken off, and a Modern layout beside it.",
    "Safe servers": "Starting and stopping without damage, and a reason whenever something refuses.",
    "Doctor and repair": "One check of everything that usually goes wrong, with the fix beside each finding.",
    "Development tools": "The jobs that used to mean editing config files by hand.",
    "Versions": "Newer PHP and MariaDB than XAMPP ships, kept side by side.",
}


def render_markdown(text: str) -> tuple[str, list[dict]]:
    """Markdown to HTML, with GitHub's "> [!NOTE]" blocks as callouts. Returns the HTML and the heading tree."""
    converter = markdown.Markdown(extensions=["tables", "fenced_code", "toc", "sane_lists", "md_in_html"],
                                  extension_configs={"toc": {"permalink": False}})
    body = converter.convert(text)

    def callout(match: re.Match) -> str:
        kind = match.group(1).lower()
        return f'<div class="note {kind}"><b>{kind}</b><p>{match.group(2).strip()}'

    body = re.sub(r"<blockquote>\s*<p>\[!(NOTE|TIP|WARNING|IMPORTANT|CAUTION)\]\s*(.*?)</p>\s*</blockquote>",
                  lambda m: callout(m) + "</p></div>", body, flags=re.S)
    body = body.replace('<div class="note caution">', '<div class="note warning">')
    return body, converter.toc_tokens


def fix_links(body: str, source: str, root: str) -> str:
    """Points links between Markdown files at their pages, or at the file on GitHub when it has no page."""
    folder = Path(source).parent

    def repoint(match: re.Match) -> str:
        target = match.group(1)
        if re.match(r"^(https?:|mailto:|#)", target):
            return match.group(0)
        path, _, anchor = target.partition("#")
        resolved = (folder / path).as_posix()
        parts: list[str] = []
        for part in resolved.split("/"):
            if part == "..":
                if parts:
                    parts.pop()
            elif part not in ("", "."):
                parts.append(part)
        resolved = "/".join(parts)
        suffix = f"#{anchor}" if anchor else ""
        if resolved in DOC_PAGES:
            return f'href="{root}{DOC_PAGES[resolved]}{suffix}"'
        return f'href="{REPOSITORY_URL}/blob/main/{resolved}{suffix}"'

    return re.sub(r'href="([^"]+)"', repoint, body)


def toc_html(tokens: list[dict]) -> str:
    """The "On this page" list from a page's second- and third-level headings."""
    lines = []
    for token in tokens:
        for second in token["children"] if token["level"] == 1 else [token]:
            if second["level"] != 2:
                continue
            lines.append(f'<a href="#{second["id"]}">{second["name"]}</a>')
            lines.extend(f'<a class="sub" href="#{third["id"]}">{third["name"]}</a>' for third in second["children"])
    return "\n".join(lines)


def section(text: str, heading: str) -> str:
    """One "## heading" section of a Markdown file, without its heading line."""
    match = re.search(rf"^## {re.escape(heading)}\n(.*?)(?=^## |\Z)", text, flags=re.S | re.M)
    if not match:
        raise SystemExit(f'README.md has no "## {heading}" section; the website is built from it.')
    return match.group(1).strip()


class Builder:
    def __init__(self, out: Path) -> None:
        self.out = out
        self.base = (SITE / "templates" / "base.html").read_text(encoding="utf-8")
        self.urls: list[str] = []

    def write(self, url: str, title: str, description: str, nav: str, content: str) -> None:
        """Wraps content in the frame and writes it as <url>index.html (or as the file the url names)."""
        depth = 0 if url.endswith(".html") else url.count("/")
        root = "../" * depth
        if url == "404.html":
            # GitHub Pages shows this page at any address, so its links cannot be relative.
            root = BASE_URL[BASE_URL.index("/", len("https://")):]
        page = self.base
        values = {
            "root": root, "title": html.escape(title), "description": html.escape(description, quote=True),
            "canonical": BASE_URL + ("" if url == "404.html" else url), "content": content.replace("{{root}}", root),
            "repository": REPOSITORY_URL, "base": BASE_URL,
        }
        for key, value in values.items():
            page = page.replace("{{" + key + "}}", value)
        page = re.sub(r"\{\{current:(\w+)\}\}", lambda m: ' aria-current="page"' if m.group(1) == nav else "", page)
        target = self.out / (url if url.endswith(".html") else url + "index.html")
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(page, encoding="utf-8", newline="\n")
        if url != "404.html":
            self.urls.append(url)

    def hand_made(self, name: str, url: str) -> None:
        """A page from site/pages: its first lines name the title, the description and the nav entry."""
        text = (SITE / "pages" / name).read_text(encoding="utf-8")
        meta = dict(re.findall(r"<!--\s*(\w+):\s*(.*?)\s*-->", text))
        self.write(url, meta["title"], meta["description"], meta.get("nav", ""), text)

    def article(self, source: str, url: str, nav: str, crumb: str, pitch: bool) -> tuple[str, str]:
        """A Markdown file as a page with an "On this page" list. Returns its title and first paragraph."""
        text = (ROOT / source).read_text(encoding="utf-8")
        title_match = re.match(r"# (.+)\n", text)
        title = title_match.group(1).strip() if title_match else Path(source).stem
        rest = text[title_match.end():] if title_match else text
        first = re.search(r"^(?![#>|`\-\s])(.+?)(?:\n\n|\Z)", rest, flags=re.S | re.M)
        summary = re.sub(r"\s+", " ", re.sub(r"[`*\[\]]|\(.*?\)", "", first.group(1))).strip() if first else title
        depth = url.count("/")
        root = "../" * depth
        body, tokens = render_markdown(rest)
        body = fix_links(body, source, root)
        closing = ""
        if pitch:
            closing = ('<div class="pitch"><div><b>Skip the manual steps next time.</b>'
                       "<span>Modern XAMPP Control Panel is free and open source.</span></div>"
                       f'<a class="btn go" href="{root}download/">Download for Windows</a></div>')
        content = f"""
<div class="top"><div class="wrap">
  <p class="logline"><span class="s">[{crumb}]</span><span>{html.escape(Path(source).name)}</span></p>
  <h1>{html.escape(title)}</h1>
</div></div>
<div class="wrap cols">
  <nav class="toc" aria-label="On this page"><h4>On this page</h4>
{toc_html(tokens)}
  </nav>
  <article class="prose">{body}{closing}</article>
</div>"""
        self.write(url, title, summary[:300], nav, content)
        return title, summary

    def features(self, readme: str) -> None:
        """The Features page: the README's feature lists, one group of cards per <details> block."""
        groups = []
        for name, block in re.findall(r"<summary><b>(.*?)</b></summary>(.*?)</details>", section(readme, "Features"), flags=re.S):
            cards = []
            for title, text in re.findall(r"^- \*\*(.+?)\.?\*\*\s*(.*?)(?=^- \*\*|\Z)", block.strip(), flags=re.S | re.M):
                paragraph, _ = render_markdown(re.sub(r"\s*\n\s*", " ", text.strip()))
                cards.append(f'<div class="card rise"><b>{html.escape(title.rstrip("."))}</b>{fix_links(paragraph, "README.md", "../")}</div>')
            groups.append(f"""
<div class="group" id="{re.sub(r'[^a-z]+', '-', name.lower()).strip('-')}">
  <header><p class="logline"><span class="s">[{html.escape(name.lower())}]</span><span>{len(cards)} features</span></p>
    <h2>{html.escape(name)}</h2><p>{FEATURE_INTROS.get(name, "")}</p></header>
  <div class="cards">{"".join(cards)}</div>
</div>""")
        content = f"""
<div class="top"><div class="wrap">
  <p class="logline"><span class="s">[features]</span><span>everything the panel does</span></p>
  <h1>Every feature, in plain words.</h1>
  <p class="lede">Nothing here needs a config file opened by hand. Each one is a button in the panel.</p>
</div></div>
<div class="wrap groups">{"".join(groups)}</div>"""
        self.write("features/", "Features", "Everything Modern XAMPP Control Panel does: clean shutdowns, Doctor and MySQL repair, "
                   "PHP and MariaDB versions, HTTPS local sites, WordPress in one step, Xdebug, Mailpit and Composer.", "features", content)

    def reference(self, readme: str) -> None:
        """The reference page: the README's how-it-works, files, troubleshooting and build sections."""
        parts = ["How versions work", "Settings and files", "Troubleshooting", "Building from source"]
        text = "\n\n".join(f"## {name}\n\n{section(readme, name)}" for name in parts)
        text += ("\n\n## More\n\n- [Translating the panel](docs/translating.md)\n"
                 "- [Checking the code signature](docs/code-signing.md)\n- [Changelog](CHANGELOG.md)\n")
        body, tokens = render_markdown(text)
        body = fix_links(body, "README.md", "../")
        content = f"""
<div class="top"><div class="wrap">
  <p class="logline"><span class="s">[docs]</span><span>how it works and where things are</span></p>
  <h1>Reference</h1>
  <p class="lede">How versions are kept side by side, which files the panel writes, and what to do when something refuses.</p>
</div></div>
<div class="wrap cols">
  <nav class="toc" aria-label="On this page"><h4>On this page</h4>
{toc_html(tokens)}
  </nav>
  <article class="prose">{body}</article>
</div>"""
        self.write("docs/", "Reference", "How Modern XAMPP Control Panel keeps PHP and MariaDB versions side by side, "
                   "the files it writes, troubleshooting and building from source.", "docs", content)

    def guides(self) -> None:
        """One page per guide in docs/guides, and the page that lists them."""
        cards = []
        for slug, error, title, pitch in GUIDES:
            self.article(f"docs/guides/{slug}.md", f"guides/{slug}/", "guides", "guide", pitch=True)
            cards.append(f'<a class="error rise" href="{{{{root}}}}guides/{slug}/"><code>{html.escape(error).replace(chr(10), "<br>")}</code>'
                         f"<b>{html.escape(title)}</b><span>{html.escape(pitch)}</span></a>")
        content = f"""
<div class="top"><div class="wrap">
  <p class="logline"><span class="s">[guides]</span><span class="er">{len(GUIDES)} errors, explained</span></p>
  <h1>XAMPP errors, fixed step by step.</h1>
  <p class="lede">Each guide gives the manual fix first, for the XAMPP you have right now. What the panel does about it comes last.</p>
</div></div>
<div class="wrap" style="padding:64px 0 104px"><div class="errors">{"".join(cards)}</div></div>"""
        self.write("guides/", "Guides", "Step-by-step fixes for the XAMPP errors people search for: MySQL shutdown "
                   "unexpectedly, port 80 in use, changing the PHP version, HTTPS on localhost.", "guides", content)

    def changelog(self) -> None:
        """The changelog page: one block per "## [version] - date" section of CHANGELOG.md."""
        text = (ROOT / "CHANGELOG.md").read_text(encoding="utf-8")
        text = re.split(r"^\[[\w.]+\]:\s", text, maxsplit=1, flags=re.M)[0]
        blocks = []
        for version, date, body in re.findall(r"^## \[(.+?)\](?: - (\S+))?\n(.*?)(?=^## \[|\Z)", text, flags=re.S | re.M):
            if not body.strip():
                continue
            rendered, _ = render_markdown(body.strip())
            blocks.append(f'<div class="release" id="v{html.escape(version)}"><div class="v"><b>{html.escape(version)}</b>'
                          f'<span>{html.escape(date or "not released yet")}</span></div>'
                          f'<div class="prose">{fix_links(rendered, "CHANGELOG.md", "../")}</div></div>')
        content = f"""
<div class="top"><div class="wrap">
  <p class="logline"><span class="s">[update]</span><span class="ok">{len(blocks)} releases</span></p>
  <h1>Changelog</h1>
  <p class="lede">What changed in each version. The panel shows the same notes before it updates itself.</p>
</div></div>
<div class="wrap" style="padding:24px 0 104px">{"".join(blocks)}</div>"""
        self.write("changelog/", "Changelog", "What changed in each version of Modern XAMPP Control Panel.", "changelog", content)

    def copy_static(self) -> None:
        """Styles, script, fonts and images, plus the screenshots and brand pictures from docs/assets."""
        shutil.copytree(SITE / "static", self.out / "assets", dirs_exist_ok=True)
        pictures = ROOT / "docs" / "assets"
        for name in ("header.png", "social-preview.png"):
            if (pictures / name).exists():
                shutil.copy2(pictures / name, self.out / "assets" / "img" / name)
        if (pictures / "screenshots").exists():
            shutil.copytree(pictures / "screenshots", self.out / "assets" / "screenshots", dirs_exist_ok=True)

    def finish(self) -> None:
        """The sitemap, robots.txt, and the file that tells GitHub Pages not to run Jekyll."""
        entries = "\n".join(f"  <url><loc>{BASE_URL}{url}</loc></url>" for url in sorted(self.urls))
        (self.out / "sitemap.xml").write_text(
            f'<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n{entries}\n</urlset>\n',
            encoding="utf-8", newline="\n")
        (self.out / "robots.txt").write_text(f"User-agent: *\nAllow: /\nSitemap: {BASE_URL}sitemap.xml\n", encoding="utf-8", newline="\n")
        (self.out / ".nojekyll").write_text("", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description="Builds the website.")
    parser.add_argument("--out", default=str(ROOT / "_site"), help="the folder to write (emptied first)")
    out = Path(parser.parse_args().out).resolve()
    if out.exists():
        shutil.rmtree(out)
    out.mkdir(parents=True)

    readme = (ROOT / "README.md").read_text(encoding="utf-8")
    builder = Builder(out)
    builder.copy_static()
    builder.hand_made("index.html", "")
    builder.hand_made("download.html", "download/")
    builder.hand_made("404.html", "404.html")
    builder.features(readme)
    builder.reference(readme)
    builder.guides()
    builder.article("docs/translating.md", "docs/translating/", "docs", "docs", pitch=False)
    builder.article("docs/code-signing.md", "docs/code-signing/", "docs", "docs", pitch=False)
    builder.changelog()
    builder.finish()
    print(f"Built {len(builder.urls) + 1} pages into {out}")


if __name__ == "__main__":
    main()
