# The website

The site at <https://clearanceclarence-software.github.io/Modern-XAMPP-Control-Panel/> is built from this folder
and from files that already exist in the repository, so nothing is written twice.

| Page | Comes from |
|---|---|
| Home, Download, 404 | `site/pages/*.html` |
| Features | the **Features** section of `README.md` |
| Reference | the **How versions work**, **Settings and files**, **Troubleshooting** and **Building from source** sections of `README.md` |
| Guides | `docs/guides/*.md`, listed in `GUIDES` at the top of `site/build.py` |
| Translating, Code signing | `docs/translating.md`, `docs/code-signing.md` |
| Changelog | `CHANGELOG.md` |
| Screenshots | `docs/assets/screenshots/*-light.png`, taken by `tools\screenshots.ps1` |

The frame around every page is `site/templates/base.html`; styles, script, fonts and images are in `site/static`.

## Looking at it

```powershell
.\tools\site.ps1
```

builds into `artifacts\site` and serves it at <http://localhost:8080>. It needs Python 3.

## Publishing

The site is published by hand from its own branch (for example `gh-pages`); no workflow builds it.

1. Build it on `main`: `.\tools\site.ps1 -NoServe` writes the finished site to `artifacts\site`.
2. Switch to the website branch and replace its contents with what is in `artifacts\site`, including the empty
   `.nojekyll` file, which tells GitHub to serve the files as they are.
3. Commit and push the branch.

One-time setup: repository **Settings › Pages › Source: Deploy from a branch**, with the website branch and
`/ (root)`.

The pages are generated from the README, `docs/guides` and the changelog, so publish again after those change,
usually once per release.

## Adding a guide

1. Write `docs/guides/<name>.md`. The first line is the title (`# ...`); `##` headings become the "On this page"
   list.
2. Add it to `GUIDES` and to `DOC_PAGES` in `site/build.py`.
3. Add its card to the guides section of `site/pages/index.html` if it belongs on the home page.

## Fonts

Bricolage Grotesque, IBM Plex Sans and IBM Plex Mono, served from `site/static/fonts` under the SIL Open Font
License (see `LICENSE.txt` there).
