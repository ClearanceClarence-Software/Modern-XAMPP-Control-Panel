<p align="center">
  <img src="docs/assets/header.png" alt="Modern XAMPP Control Panel: the control panel XAMPP should have shipped with" width="100%">
</p>

<p align="center">
  <a href="https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/ClearanceClarence-Software/Modern-XAMPP-Control-Panel?style=flat-square&color=F47A26&label=release"></a>
  <a href="https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/total?style=flat-square&color=F47A26"></a>
  <a href="https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/actions/workflows/ci.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/ci.yml?style=flat-square&label=build"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square">
  <img alt=".NET 11 + Avalonia" src="https://img.shields.io/badge/.NET%2011-Avalonia-512BD4?style=flat-square">
  <img alt="Code signed" src="https://img.shields.io/badge/releases-code%20signed-2EA043?style=flat-square">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/github/license/ClearanceClarence-Software/Modern-XAMPP-Control-Panel?style=flat-square"></a>
</p>

<p align="center">
  <a href="https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/latest"><b>Download for Windows</b></a>
  &nbsp;·&nbsp;
  <a href="https://clearanceclarence-software.github.io/Modern-XAMPP-Control-Panel/">Website</a>
  &nbsp;·&nbsp;
  <a href="#a-quick-tour">Tour</a>
  &nbsp;·&nbsp;
  <a href="#features">Features</a>
  &nbsp;·&nbsp;
  <a href="#quick-start">Quick start</a>
  &nbsp;·&nbsp;
  <a href="#troubleshooting">Troubleshooting</a>
  &nbsp;·&nbsp;
  <a href="CHANGELOG.md">Changelog</a>
</p>

<br>

**Modern XAMPP Control Panel** is the control panel XAMPP should have shipped with. It starts and
stops your servers without corrupting a database, says in plain words why something won't start,
repairs it when it can, keeps PHP and MariaDB current, and sets up a WordPress site with HTTPS from
nothing but a name.

It replaces only the panel. Apache, MariaDB, PHP and your projects stay where they are, and the
original `xampp-control.exe` keeps working beside it. One signed, self-contained `.exe`: no
installer, no runtime, nothing moved in your XAMPP folder that you didn't ask for.

<table>
<tr>
<td width="33%" valign="top"><b>Safe</b><br>MySQL is shut down, never killed. Configs are tested before a start. Anything the panel replaces is kept, so every change can be taken back.</td>
<td width="33%" valign="top"><b>Clear</b><br>No more "shutdown unexpectedly". The panel names the port, the program, the file and the line, and Doctor checks everything in one go.</td>
<td width="33%" valign="top"><b>Complete</b><br>PHP and MariaDB versions, HTTPS sites, WordPress in one step, Xdebug, Mailpit, Composer, databases and logs, without opening a config file.</td>
</tr>
</table>

> [!NOTE]
> This is an unofficial, community project by [CC Software](https://github.com/ClearanceClarence-Software).
> It is not affiliated with or endorsed by Apache Friends. XAMPP is a trademark of Apache Friends.

<br>

<table>
<tr>
<td width="50%" align="center"><img src="docs/assets/screenshots/main-light.png" alt="The Modern layout: a sidebar, and the modules as rows with a switch" width="100%"><br><sub><b>Modern</b>: everything in one window, the default</sub></td>
<td width="50%" align="center"><img src="docs/assets/screenshots/classic-light.png" alt="The Classic layout: the module table with Apache, MySQL and Mailpit running" width="100%"><br><sub><b>Classic</b>: the layout you already know</sub></td>
</tr>
</table>

## New in 1.2

- **nginx beside Apache.** A second web server, installed from its row. It serves the same sites, and the panel swaps the two with one question.
- **More Extras.** Imagick, APCu and Redis as one-click PHP extensions, switched on in php.ini, and Cloudflare Tunnel for a temporary public address. Each row says whether you have the newest version.
- **PowerShell terminals.** Shell and a site's Terminal button can open PowerShell instead of the command prompt.
- **Hide modules you never use.** Mercury, Tomcat, FileZilla and nginx can be left out of the module list.
- **Clearer switches in the Modern layout.** The switch leads each row, with "Start" or "Running" beside it.

1.1 brought PHP versions per site, old PHP for old sites, the panel's own title bars and German. 1.0 brought the Modern layout, Doctor, MySQL repair, CMS sites, Extras and the security suggestions.

The full list is in the [changelog](CHANGELOG.md).

## A quick tour

Every picture here is the app itself, taken by `tools\screenshots.ps1` on a pretend PC.

<table>
<tr>
<td width="38%" valign="top"><h3>Two layouts, one panel</h3>Modern, the default, has the tools in a sidebar as pages of one window, with a switch on every module. Classic is the module table you know, with the tools as windows. One button in the title bar switches.</td>
<td><img src="docs/assets/screenshots/classic-light.png" alt="The Classic layout" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Doctor finds it, and fixes it</h3>One check of everything that usually goes wrong: ports, Apache's config, MySQL's data, the hosts file, the certificate and your sites. Each finding has its fix beside it, including the repair for "MySQL shutdown unexpectedly".</td>
<td><img src="docs/assets/screenshots/doctor-light.png" alt="The Doctor's report" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>A new WordPress site from a name</h3>Type a name and press Install. The panel downloads WordPress in your language, creates the database and its own user, writes the config, runs the installer and gives the site an <code>https://name.test</code> address. Joomla and Drupal are prepared up to their own installer.</td>
<td><img src="docs/assets/screenshots/wordpress-light.png" alt="The New site window" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Several PHP versions, side by side</h3>Install another PHP from the official builds (checksum verified), switch between installed versions in seconds, and update the active one with one button. Each site can run on its own version, and old sites can have PHP 5.6 or 7.</td>
<td><img src="docs/assets/screenshots/versions-light.png" alt="Several PHP versions, side by side" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>MariaDB too, with your data</h3>A new MariaDB starts with a copy of your databases after a clean shutdown and <code>mariadb-upgrade</code>. The previous version keeps its own copy, so switching back gives you exactly what you had.</td>
<td><img src="docs/assets/screenshots/versions-mariadb-light.png" alt="MariaDB too, with your data" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Updates announce themselves</h3>At startup, and once a day, the panel looks for newer builds of the PHP, MariaDB, Mailpit and Xdebug you have installed. A count on Versions and an arrow on the row are the whole notice.</td>
<td><img src="docs/assets/screenshots/new-versions-light.png" alt="Updates announce themselves" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Port conflicts, solved</h3>When something else holds port 80 or 443, the panel names it and offers the fix: stop it, or move Apache to a free port and update the config for you.</td>
<td><img src="docs/assets/screenshots/port-conflict-light.png" alt="Port conflicts, solved" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Errors you can read</h3>Apache's config is tested before it starts. A typo shows up as the file and the line, not as "Apache shutdown unexpectedly".</td>
<td><img src="docs/assets/screenshots/config-error-light.png" alt="Errors you can read" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Local sites with HTTPS</h3>Give a folder a name like <code>shop.test</code>. The panel writes the virtual host, the hosts entry and a certificate from a local authority Windows trusts, so the browser shows the padlock.</td>
<td><img src="docs/assets/screenshots/sites-light.png" alt="Local sites with HTTPS" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>PHP settings and Xdebug</h3>The settings people actually change, extensions as checkboxes, and Xdebug installed with one click in the build that matches your PHP.</td>
<td><img src="docs/assets/screenshots/php-light.png" alt="PHP settings and Xdebug" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Databases at a glance</h3>Every database with its size, and the chosen one beside the list: tables, collation and its last export. Export to a plain <code>.sql</code> file, import, drop, or open it in phpMyAdmin.</td>
<td><img src="docs/assets/screenshots/databases-light.png" alt="Databases at a glance" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Logs in one place</h3>Every server log in one window, each with a count of its recent errors. Lines are split into time, level and message, and a timeline shows when things went wrong.</td>
<td><img src="docs/assets/screenshots/logs-light.png" alt="Logs in one place" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>See what listens where</h3>Every program that listens on a port, with what the port is for. XAMPP's own are marked, and anything standing in the way of Apache or MySQL is called out.</td>
<td><img src="docs/assets/screenshots/netstat-light.png" alt="See what listens where" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>Composer, WP-CLI and Node.js</h3>Extras installs them into the XAMPP folder with one click. Every terminal the panel opens has them on its path, beside PHP and MySQL; Windows itself is not changed.</td>
<td><img src="docs/assets/screenshots/extras-light.png" alt="The Extras window" width="100%"></td>
</tr>
<tr>
<td width="38%" valign="top"><h3>nginx beside Apache</h3>Versions installs nginx as a second web server. It serves the same sites on the same ports, and the panel swaps the two with one question.</td>
<td><img src="docs/assets/screenshots/versions-nginx-light.png" alt="The Versions window at nginx" width="100%"></td>
</tr>
</table>

## Why switch

| | XAMPP Control Panel | Modern XAMPP Control Panel |
|---|---|---|
| Stopping MySQL/MariaDB | Ends the process | Clean shutdown with `mariadb-admin`, so InnoDB flushes its logs |
| "MySQL shutdown unexpectedly" | A forum search | Doctor says why and repairs the data, keeping your databases |
| When a server won't start | "Shutdown unexpectedly" | `httpd -t` runs first; otherwise the last lines of the error log show in the panel |
| Ports in use | Generic warning | Names the program and PID, then offers to end it, stop IIS, or move the module |
| PHP / MariaDB versions | Whatever came with XAMPP | Install, update, switch and roll back, from the official feeds |
| Local sites | Edit `httpd-vhosts.conf` and the hosts file by hand | `https://myproject.test` in one click, with a certificate Windows trusts |
| A new WordPress, Joomla or Drupal site | Download, unzip, phpMyAdmin, config, installer | A name and one button |
| php.ini | Open it in Notepad | Common settings, every extension, and Xdebug with one button |
| Composer, WP-CLI, Node.js | Install each yourself and fix PATH | One click each, on the path of the panel's terminals |
| Mail from PHP | Goes nowhere, or everywhere | Mailpit catches it at `localhost:8025` |
| Databases | phpMyAdmin | Sizes, export, import and drop from the panel, with phpMyAdmin one click away |
| Logs | One file at a time, in Notepad | One window: every log, lines split into time and level, errors counted |
| Updates for PHP and MariaDB | You find out yourself | Announced in the panel, installed with one click |
| Admin prompts | Every service action | Once per session |
| Look and feel | 2010s VCL, one theme | Classic or Modern layout, light and dark, tray icon |

## Quick start

1. Download `ModernXamppControlPanel-<version>-win-x64.zip` from the
   [latest release](https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/latest).
2. Unzip `XamppControl.exe` anywhere, for example next to `xampp-control.exe` in `C:\xampp`.
3. Run it. It finds XAMPP in its own folder, the folder above it, or `C:\xampp`. If none of those has
   an install it says which folders it checked and lets you pick the right one or download XAMPP.

To find it from Windows search afterwards, tick **Config › Show in the Start menu**. The panel opens in
the Modern layout; the layout button in the title bar switches to Classic, the module table you know.

**Requirements:** Windows 10 or 11 (x64) and XAMPP for Windows, any recent version. The original
control panel keeps working; the two can be used side by side.

> [!TIP]
> Windows SmartScreen may warn about an unrecognized app the first time. Choose
> **More info › Run anyway**. Official releases are code-signed;
> [docs/code-signing.md](docs/code-signing.md) shows how to check the signature.

## Features

<details open>
<summary><b>The panel</b></summary>
<br>

- **Two layouts.** Modern, the default, has a sidebar, the tools as pages of one window, and a switch
  on every module. Classic is the familiar module table (Service, PIDs, Ports, Start/Stop, Admin,
  Config, Logs) with the tools as windows. Both have every feature, and the layout button in the
  title bar switches between them with one click.
- **Its own title bars.** Every window has a title bar in the theme's colors in place of Windows' own.
  The main window's holds the name, the version and the About, layout and theme buttons.
- **Your language.** English, German, Norwegian Bokmål and Turkish are built in; Config › Language switches at once. Adding a
  language is one JSON file, see [docs/translating.md](docs/translating.md).
- **Light and dark themes.** Follows Windows by default; the sun/moon button switches.
- **Tray icon.** Shows what runs, starts and stops modules from its menu, keeps the panel out of
  the taskbar when minimized.
- **One admin prompt per session.** Service actions and the hosts file reuse a single elevation.
- **Start all and Stop all.** In the panel and in the tray menu. Start all starts the modules ticked
  as Autostart, or Apache and MySQL when none is.
- **Quit asks.** Closing with Apache or MySQL running offers a clean stop or leaving them running.
- **Updates itself.** The panel shows when a newer version exists; What's new lists every release since
  yours and installs the newest with one click (signed zip, checksum verified, the exe swapped on restart).
- **Crash reports.** An unrecoverable error shows a window with the details and a button to open
  an issue; the report is also saved to `crash.log`.
</details>

<details>
<summary><b>Safe servers</b></summary>
<br>

- **Clean MySQL/MariaDB shutdown.** Stop always tries `mariadb-admin shutdown` first. A hard kill is
  only offered as **Force stop** when that fails, and it tells you InnoDB will run crash recovery.
- **Startup failures explained.** `httpd -t` runs before Apache starts and names the broken line.
  If Apache or MySQL exits right after starting, the last lines of `error.log` or `mysql_error.log`
  appear in the panel.
- **Port conflicts found and fixed.** Before a module starts, the panel names the program and PID
  holding each port. A dialog offers to end that program, stop IIS when Windows itself holds the
  port, or move Apache to 8080/4433 (MySQL to 3307) with the config files and settings updated.
- **Netstat.** Every program that listens on a port, one entry each, with what its ports are for
  (Apache, MySQL, HTTP, Remote Desktop…), who can reach it, and a warning when a foreign program
  blocks a stopped module. Select one for its details and to open it in the browser, show its
  folder, copy, or end it. Search, or narrow to XAMPP's programs or the blocking ones.
- **Logs.** Every server log in one side list, each with a count of its recent errors. The
  chosen log is followed live, like `tail -f`, with each line split into time, level and message, a
  filter, a "Problems" switch, and a timeline that shows when things went wrong and jumps there.
</details>

<details>
<summary><b>Doctor and repair</b></summary>
<br>

- **Doctor.** One check of everything the panel knows how to detect: the Visual C++ runtime, who
  holds Apache's and MySQL's ports, Apache's config syntax, MySQL's data, the hosts file, the HTTPS
  certificate, and each site's folder and PHP version. Each finding has its fix beside it where the
  panel has one. Nothing is changed until you press a fix.
- **MySQL repair.** When MySQL "shut down unexpectedly" because its data is damaged, Doctor repairs
  it. The first step sets the Aria log files aside and keeps everything. If MySQL still doesn't
  start, the second step restores the system tables from XAMPP's `mysql\backup`, keeps all your
  databases, and sets root's password and the logins of your CMS sites again. Nothing is deleted:
  the old data folder is kept whole beside the new one.
- **Security suggestions.** With the servers running, Doctor says when MySQL's root has no password
  and when MySQL or Apache answer other computers on the network. "Set a password…" makes one up,
  gives it to root, saves it in the panel and writes it to phpMyAdmin's config. "This PC only"
  binds MySQL to 127.0.0.1.
</details>

<details>
<summary><b>Development tools</b></summary>
<br>

- **Sites with HTTPS.** Give each project its own address, such as `https://myproject.test`. Apply
  writes the virtual hosts to a marked block in `httpd-vhosts.conf`, tests the config, adds the
  names to the hosts file, issues a certificate from a local authority Windows trusts, and restarts
  Apache. `localhost` keeps serving `htdocs`. Each site has Editor and Terminal buttons.
- **PHP version per site.** The PHP column in Sites keeps a site on Default (the PHP XAMPP runs) or
  gives it any other installed version. Apache starts a helper for each version in use and stops it
  again; the site's Terminal button puts that PHP first on the path. A site on its own version can be
  slower than on Default, and uses that version's own `php.ini`.
- **nginx beside Apache.** Versions installs nginx as a second web server. It serves the same sites, with
  HTTPS and each site's PHP version, and the panel swaps the two with one question, since they share their
  ports. PHP runs through helper processes there, and nginx does not read `.htaccess` files.
- **CMS sites in one go.** CMS › New site takes a name and does the rest. For WordPress that is
  everything: it downloads the version you pick (latest, release candidate, beta, nightly or an older
  branch) in your language, creates the database and a user for that site only, writes
  `wp-config.php`, runs the installer and adds `https://name.test`. For Joomla and Drupal it does
  everything up to their own installer and hands you the database details. Every step is shown and a
  failed one is undone. The CMS list has the sites with their admin pages one click away, and
  deletes one completely (folder, database, user and address) after saving a copy of its database.
- **Extras.** Composer, WP-CLI and Node.js (the newest LTS) installed into `tools\` in the XAMPP
  folder with one click each. The Terminal button on a site has them on its path, beside PHP and
  MySQL; Composer and WP-CLI run with whichever PHP is active. Windows' own PATH is not changed.
- **PHP settings.** The values everyone changes (memory limit, upload size, time limits, display
  errors, time zone) and every extension in `php\ext` with a check box. The previous file is kept
  as `php.ini.bak`.
- **Xdebug with one button.** Installs the build that matches your PHP (version, thread safety,
  compiler) from PECL, turns it on in debug mode on port 9003, and off again when you want speed.
- **Mail catcher.** Installs [Mailpit](https://github.com/axllent/mailpit) and points `mail()` at
  it. Every message shows at `http://localhost:8025` instead of leaving your computer.
- **Databases.** A searchable list with sizes, and the chosen database beside it: tables, collation
  and its last export. Export to a timestamped `.sql` (routines, events and triggers included), import
  into a new or existing database, open it in phpMyAdmin, drop.
</details>

<details>
<summary><b>Versions</b></summary>
<br>

- **PHP and MariaDB.** Install a new version straight from windows.php.net or
  downloads.mariadb.org (SHA-256 verified) or from a zip, switch between installed versions in
  seconds, switch back after any install or switch, remove what you no longer need.
- **Old PHP for old sites.** Versions also offers the last builds of PHP 5.6 and 7.0 to 8.0. They
  install beside the others for single sites (Sites › PHP) and never become the default. They get no
  security fixes anymore, so they are for local work on old sites only.
- **Updates are announced.** At startup and once a day the panel looks for newer builds of the PHP,
  MariaDB, Mailpit and Xdebug you have installed. A count on Versions and an arrow on the
  module's row say so; "Update to 8.5.13" on the active row installs it, and the panel then asks
  whether to remove the build it replaced. A whole new PHP branch is mentioned once, not nagged about.
- **FileZilla Server.** XAMPP still ships FileZilla Server 0.9.41 from 2012. Versions
  runs the official 1.x installer you downloaded and the FileZilla row then controls the new
  server. (1.x can't read 0.9's settings, so FTP users are set up again in its Admin program.)
- **XAMPP-style configuration.** Editor, browser, XAMPP folder, autostart per module, start
  minimized, minimize to tray, update check, port check on startup, debug output, two-tone or plain
  icons, Service and Port Settings, User Defined Files and Log Options.
</details>

## How versions work

The active build always lives where XAMPP expects it (`C:\xampp\php` and `C:\xampp\mysql`), so
Apache's config and `my.ini` keep working. Other builds are kept in `C:\xampp\versions\php\<version>`
and `C:\xampp\versions\mariadb\<version>`, and switching swaps the folders.

**PHP.** Only PHP 8 Thread Safe x64 builds can be the default, because XAMPP runs PHP as an Apache
module. A site with a PHP version of its own (Sites › PHP) is answered by that version's
`php-cgi.exe` instead, which the panel runs on a local port while Apache runs; that is how PHP 5.6 and
7 can serve single sites. A new version carries over your `php.ini`, PEAR and XAMPP's extras. Extensions the new build
doesn't include are commented out in `php.ini` and listed in the log. On every install or switch,
the DLLs PHP shares with Apache (OpenSSL, libssh2, nghttp2, …) are synced, using the newer copy of
each, so `php_curl` and `mod_ssl` both load.

**MariaDB.** Each version keeps **its own databases**. They can't share one data folder: a newer
server converts the data files so older servers can't open them. Installing a newer version:

1. optionally saves an SQL dump of all databases to `C:\xampp\mysql_dumps`,
2. does a full clean shutdown (`innodb_fast_shutdown=0`),
3. copies the data folder, `my.ini`, scripts and batch files into the new version,
4. starts it and runs `mariadb-upgrade`, repairing Aria system tables if needed.

The previous version stays installed with its own untouched copy, so switching back gives you the
exact state from before the update. Downgrades are refused.

## Settings and files

| What | Where |
|---|---|
| Settings | `%AppData%\XamppControl\settings.json` |
| Optional log file | `%AppData%\XamppControl\xampp-control.log` |
| Crash reports | `%AppData%\XamppControl\crash.log` |
| Local certificate authority | `%AppData%\XamppControl\local-ca.pfx` (private) and `local-ca.crt` (public) |
| Site certificate | `C:\xampp\apache\conf\ssl.crt\modern-xampp-local.crt` and `ssl.key\modern-xampp-local.key` |
| Downloads | `%TEMP%\XamppControl` |
| Installed versions | `C:\xampp\versions\` |
| SQL dumps | `C:\xampp\mysql_dumps\` |
| Mailpit | `C:\xampp\mailpit\` (exe, `mailpit.db`, `mailpit.log`) |
| Extras (Composer, WP-CLI, Node.js) | `C:\xampp\tools\`, one folder each |
| What a MySQL repair set aside | `C:\xampp\mysql\repair-<date>\` and `C:\xampp\mysql\data-before-repair-<date>\` |

The local certificate authority's private key (`local-ca.pfx`) can sign certificates your browser
trusts, the same way mkcert works. It never leaves your computer, but keep it private, and remove
"Modern XAMPP Control Panel Local CA" from Windows' certificate manager (`certmgr.msc`, Trusted Root
Certification Authorities) if you stop using the panel.

The MySQL root password (Config › Service and Port Settings) is only used for clean shutdowns,
dumps, the Databases window and upgrades. It is stored in plain text in `settings.json`, which is
fine for a local development machine but worth knowing.

## Troubleshooting

Start with **Doctor**: it checks the usual causes in one go and offers the fix beside each finding.

<details>
<summary><b>MySQL shut down unexpectedly</b></summary>
Open Doctor. If the MySQL data row says the data is damaged, <b>Repair…</b> fixes it in two steps and keeps your databases; the old data folder is kept beside the new one. To do it by hand on the stock panel, see <a href="docs/guides/mysql-shutdown-unexpectedly.md">the step-by-step guide</a>.
</details>

<details>
<summary><b>MySQL won't stop cleanly</b></summary>
Set the root password under Config › Service and Port Settings. If the server really is stuck, use <b>Force stop</b>.
</details>

<details>
<summary><b>A module runs as a Windows service</b></summary>
Updates and version switches need the module to run normally. Untick its Service checkbox first (this asks for admin rights).
</details>

<details>
<summary><b>A site shows "Not secure"</b></summary>
Click <b>Trust</b> in the Sites window and answer Yes to Windows' warning. Firefox keeps its own certificate list: import <code>local-ca.crt</code> there, or set <code>security.enterprise_roots.enabled</code> to <code>true</code> in <code>about:config</code>.
</details>

<details>
<summary><b>A site name doesn't resolve</b></summary>
The hosts file is only changed after the admin prompt. If you canceled it, or an antivirus blocked the change, click <b>Apply</b> again.
</details>

<details>
<summary><b>Apache won't start after a PHP change</b></summary>
The panel shows the reason from <code>error.log</code>. Use <b>Switch back</b> in the Versions window to return to the previous PHP.
</details>

<details>
<summary><b>Xdebug install says PECL has no build</b></summary>
PECL builds each Xdebug release per PHP branch and compiler; a brand-new PHP may have to wait a release. Try again after the next Xdebug version, or install an older PHP branch from the Versions window.
</details>

<details>
<summary><b>Mail from PHP still doesn't show in Mailpit</b></summary>
Check that the Mailpit row is running and that <code>php.ini</code> has <code>sendmail_path</code> pointing at <code>mailpit.exe sendmail</code> (the install sets it; Apache must restart afterwards). Code that uses its own SMTP settings (PHPMailer, Laravel) should point at <code>127.0.0.1:1025</code>.
</details>

## Building from source

Requirements: the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).

```powershell
git clone https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel.git
cd Modern-XAMPP-Control-Panel
dotnet run --project panel
```

Self-contained single-file build, as published in releases:

```powershell
dotnet publish panel -p:PublishProfile=win-x64
# panel\bin\publish\win-x64\XamppControl.exe
```

Official releases are built and signed by the maintainer only; a build of your own is unsigned, and that
is expected. GitHub Actions checks that each push formats, builds and passes the tests. See
[docs/code-signing.md](docs/code-signing.md) for checking a release's signature and
[docs/testing.md](docs/testing.md).

## Repository layout

| Folder | What is in it |
|---|---|
| `panel/` | The control panel itself: the app's code, views, styles, icons and language files |
| `tests/` | The unit tests |
| `docs/` | Guides, the testing checklist, screenshots and brand assets |
| `site/` | The website's builder, pages and styles |
| `tools/` | Scripts for releases, screenshots, brand images, the website and winget |

## Contributing

Issues and pull requests are welcome; the issue forms ask for the log, which usually shows the
cause. The code style is defined in `.editorconfig` (Allman braces, 120 columns, `_camelCase` private
fields, analyzers at `latest-recommended`) and explained, with examples, in
[CODING_STANDARDS.md](CODING_STANDARDS.md). Before opening a pull request, run:

```powershell
dotnet format XamppControl.slnx --verify-no-changes
dotnet build XamppControl.slnx
dotnet test XamppControl.slnx
```

and make sure none of them reports anything. The tests in `tests/` cover the parsers (release feeds,
`php.ini`, virtual hosts, the hosts file, port rewriting, server log lines, the CMS release feeds,
`wp-config.php`) and the file work of the MySQL repair; add one when you change those.

## Screenshots

`.\tools\screenshots.ps1` retakes the pictures in this README from the app itself, posed on a pretend PC, without
touching your XAMPP; `.\tools\brand.ps1` then renders the header and the social preview around the main window's
screenshot. `XamppControl.exe --mock` opens the pretend PC to click around in. See
[docs/screenshots.md](docs/screenshots.md).

## Translating

Every text is in `panel/Lang/en.json`. Copy it to `panel/Lang/<code>.json`, translate the values, and open a pull request;
[docs/translating.md](docs/translating.md) has the rules and shows how to try a translation without building.

## Security

Please report security problems privately through the repository's **Security** tab, not in a public
issue. [SECURITY.md](SECURITY.md) says what counts and what to include.

## License

[MIT](LICENSE) © ClearanceClarence / CC Software.

XAMPP is a trademark of [Apache Friends](https://www.apachefriends.org/).
Apache, MariaDB, MySQL, PHP, Xdebug and Mailpit are trademarks or projects of their respective owners.

<p align="center">
  <sub>Built with <a href="https://avaloniaui.net/">Avalonia</a> and .NET 11 · Made in Skien, Norway</sub>
</p>
