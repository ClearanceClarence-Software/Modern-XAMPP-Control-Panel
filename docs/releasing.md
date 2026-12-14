# Releasing

Maintainer's notes. Releases of Modern XAMPP Control Panel are made and signed by the maintainer only, on the
maintainer's PC. Nobody else signs this program: a fork or a build of your own is an unsigned build under your
own name, and must not be passed on as an official release. GitHub Actions only checks that every push builds
(`.github/workflows/ci.yml`), and the signing key is not on GitHub: it lives in Certum's cloud and is reached
through SimplySign Desktop.

## Making a release

1. Set `<Version>` in `panel\XamppControl.csproj` and add the version's section to `CHANGELOG.md` (and, for a release that deserves more than the list, a post in `docs\releases\v<version>.md`, which then becomes the release notes):

   ```markdown
   ## [0.2.2] - 2026-11-02
   ```

2. Commit and push.
3. Start **SimplySign Desktop** and log in, so the certificate shows up in your certificate store.
4. From the repository folder, in PowerShell 7:

   ```powershell
   $env:GITHUB_TOKEN = gh auth token
   .\tools\release.ps1 -Sign -Upload
   ```

   The script checks formatting, publishes the single-file exe, signs it with SHA-256 and a Certum timestamp,
   verifies the signature, zips it into `artifacts\` with a `.sha256` file, and creates a **draft** release for the
   tag with the changelog section as its notes. Running it again replaces the files in the same draft.
5. Open the draft on GitHub, check it, and click **Publish release**. Publishing creates the tag.

Without `-Sign` the build is unsigned and its notes say so; without `-Upload` the zip stays in `artifacts\` for a
manual upload. `-CertificateThumbprint` picks a certificate when the store has more than one.

## Requirements on the release PC

- PowerShell 7, the .NET 11 SDK and the GitHub CLI (`winget install GitHub.cli`)
- `signtool.exe` from the Windows SDK (the "Signing Tools for Desktop Apps" feature is enough)
- SimplySign Desktop with the Certum certificate
