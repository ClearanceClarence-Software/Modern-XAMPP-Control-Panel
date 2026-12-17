# Changelog

All notable changes to Modern XAMPP Control Panel. The release script copies the section for each version into
its GitHub release.

## [Unreleased]

## [1.2.2] - 2026-12-17

### Added

- **phpMyAdmin updates from Versions.** The phpMyAdmin that XAMPP ships is often older than a PHP installed
  since, and then fails with an error page. Versions has a phpMyAdmin section that shows the installed version
  and the newest one, and updates with one button: the download is checked against phpmyadmin.net's checksum,
  config.inc.php is carried over, and the previous version is kept in a folder beside the new one.

- **Doctor finds the setting that stops phpMyAdmin on PHP 8.5.** With session.upload_progress.enabled on in
  php.ini, as XAMPP has it, PHP 8.5 and newer refuse every change an app makes to its session settings, and
  phpMyAdmin stops with "Call to a member function getDisplay() on null". Doctor reports it with a button that
  switches it off and restarts the web server.

### Changed

- **A new PHP gets a php.ini that works.** Installing or switching to PHP 8.5 or newer switches
  session.upload_progress.enabled off in its php.ini, and the log says so.

### Fixed

- **phpMyAdmin opens under nginx.** Open in phpMyAdmin (Databases and Ports) insisted on Apache and offered to
  start it, also while nginx was running and serving phpMyAdmin. A running nginx is now enough.

## [1.2.1] - 2026-12-15

### Changed

- **Sites has room for the folder.** The folder field gets all the width the row has left, and Browse, Editor,
  Terminal and Remove are icon buttons with tooltips, so a row is no longer crowded in a narrow window.
- **The panel log fills the Modules page.** In the Modern layout the log now takes all the height the module
  rows leave, so it grows when modules are hidden or the window is made taller.
- Avalonia, the framework the panel is drawn with, is updated from 12.2.1 to 12.2.2.

## [1.2.0] - 2026-12-14

### Added

- **Hide modules you never use.** Config has "Modules to hide": tick Mercury, Tomcat, FileZilla or nginx and the
  module list leaves them out. They stay installed and can be shown again.

- **Remember the choice when quitting.** The "still running" question has a "Remember my choice" box: tick
  it, and Stop and quit or Leave running becomes what Quit does from then on. Config has the setting, with
  "Ask every time" to get the question back.
- **nginx as a second web server.** A new row under Apache offers Install: Versions downloads nginx.org's
  stable Windows build into the XAMPP folder and keeps it current. A Mailpit that is not installed yet gets
  the same Install button. It serves localhost, phpMyAdmin and every site from
  the Sites tool, with HTTPS and each site's PHP version, and its configuration is written from the sites on
  every start. Apache and nginx share their ports, so one runs at a time and the panel offers to swap them.
  PHP runs through helper processes, which can be slower than Apache's built-in PHP, and nginx does not read
  .htaccess files. Doctor knows the two take turns, so the stopped one is not reported as blocked.

- **Extras knows what is newest.** Each tool's row says whether you have the newest version or which one is
  available, and the button reads "Update to …" or "Reinstall" to match.
- **More Extras, in two groups.** Extras now lists tools and PHP extensions separately. New: Cloudflare Tunnel
  (a temporary public address for a local site), and the APCu and Redis extensions, installed and switched on
  in php.ini the same way as Imagick. Redis is the extension only; the server is not included.
- **Remove in Extras.** Every installed tool and extension has a Remove button. A tool's folder is deleted; an
  extension is switched off in php.ini, the web server is restarted, and its file is deleted.
- **PHP info, in the panel's style.** PHP settings has a "PHP info" button: everything PHP reports about itself
  (phpinfo) opens in the browser in the panel's colors, light or dark, with a list of sections and a search.
  On top are the values looked up most (memory limit, uploads, OPcache, Xdebug, errors) and every loaded
  extension. Sections fold, values that differ from the master value are marked, and PHP's original page is
  one click away. It works while Apache and nginx are stopped.
- **Imagick in Extras.** One button installs the Imagick extension for the default PHP, with the ImageMagick
  libraries it needs, switches it on in php.ini and restarts Apache. After a switch to another PHP version,
  install it again for that one.
- **PowerShell terminals.** Config has a Terminal choice: the Shell button and a site's Terminal button open
  the command prompt as before, or PowerShell (version 7 when installed), with the same folders on the PATH.

### Changed

- **Config in tabs.** The configuration window has four tabs (General, Appearance, Modules, Advanced) with
  one setting per row, the name on the left and its control on the right. Nothing scrolls any more.
- **Versions sections fold.** Click a section's heading (PHP, MariaDB, FileZilla Server, nginx, Mailpit) to
  fold it. A folded section still says what is installed, and the panel remembers what you folded.
- **Modern is the default layout.** A new installation opens in the Modern layout. A panel that was used
  before keeps the layout it had; the button in the title bar switches.
- **PHP settings offer the usual values.** Each field is now a list you can also type in: common sizes, times
  and time zones are one click, and any other value still works.
- **Versions and Extras use the whole page** in the Modern layout, where they were a narrow column with empty
  space beside it.
- **The Modern layout's switches say what they do.** The switch is now the first thing in a module's row,
  with a word beside it: "Start" while the module is stopped, "Running" while it runs.

### Fixed

- **A new extension line lands where you look for it.** Switching on an extension that php.ini had no line for
  put the line after the last extension line of any kind, which could be under a zend_extension line in a
  section at the end of the file. It now goes into the list of extension= lines, and Extras says which line.

## [1.1.0] - 2026-12-10

### Added

- **PHP version per site.** Sites has a PHP column: a site stays on Default (the PHP XAMPP runs) or takes any
  other version installed under Versions. Apache starts a helper for each version in use and stops it again,
  and its row shows which ones run. A site's terminal gets its own PHP first on the PATH, and Doctor judges a
  WordPress site by the version it runs on. A site on its own version can be slower than on Default.
- **Old PHP for old sites.** Versions also offers the last builds of PHP 5.6 and 7.0 to 8.0, marked as old. They
  are installed beside the others for single sites and never become the default, with a warning that they get
  no security fixes anymore.
- **A layout button.** One click on the new button beside the theme button switches between the Classic and
  the Modern layout. The setting under Config stays.
- **German.** The whole panel is available in German (Config › Language), translated by Zeynep GÜLER. Thank you!
- A language file can name its translator (`"$translator"`), and the About window lists them from the files.

### Changed

- **The panel's own title bars.** Every window now has a title bar in the theme's colors in place of Windows'
  own. The main window's carries the name, the version and the About, layout and theme buttons, so the large
  header under it is gone and the window is a little shorter; tool windows and dialogs show their title in the
  middle.
- **The update notice.** A newer version of the panel is now announced by a proper notice instead of a small
  pill beside the version number: an orange mark, "Update available" and the version, in the header of the
  Classic layout and at the bottom of the Modern sidebar. It opens What's new as before.
- The panel is built on .NET 11 instead of .NET 10. The runtime is inside the exe as before, so there is
  nothing to install.

### Fixed

- **A failed clean shutdown of MySQL now says why.** The log showed only "connect to server failed" and told
  you to set the root password "under Config", whatever the cause. It now includes MySQL's own reason, and the
  advice fits it: when the login was refused it names where the password goes (Config › Service and Ports ›
  Root password); when MySQL doesn't answer at all it says so and points to Force stop and Doctor.

## [1.0.1] - 2026-12-06

### Added

- **Turkish.** The whole panel is available in Turkish (Config › Language), translated by NovaYear. Thank you!
  The About window lists the translators.

### Changed

- Avalonia, the framework the panel is drawn with, is updated from 12.1.5 to 12.2.1.

## [1.0.0] - 2026-12-05

The first stable release. The panel now does the whole job: it runs the servers safely, says what is wrong,
repairs what it can, keeps PHP and MariaDB current, and sets up sites from a name. It also has a second,
Modern layout beside the Classic one.

### Added

- **A Modern layout.** Config › Layout switches the main window between Classic and Modern. Modern has a
  sidebar: Sites, CMS, Databases, Logs, Ports, PHP settings and Versions open as pages in the main window
  instead of windows of their own. The modules are rows with a switch that starts and stops them, with their
  ports and process ids as labels, and the panel log sits below them. Classic stays the default and works as
  before; both layouts share the same tools, so nothing is missing from either.
- **Doctor.** A new Doctor button (a page in the Modern layout) runs every check the panel knows in one go:
  the Visual C++ runtime, who holds Apache's and MySQL's ports, Apache's config syntax, MySQL's data, the
  hosts file, the HTTPS certificate, and each site's folder and PHP version. Each finding has its fix beside
  it where the panel has one.
- **MySQL repair.** When MySQL "shut down unexpectedly" because its data is damaged, Doctor repairs it. The
  first step sets the Aria log files aside and keeps everything. If MySQL still doesn't start, the second
  step restores the system tables from XAMPP's `mysql\backup`, keeps all your databases, and sets root's
  password and the logins of your CMS sites again. Nothing is deleted: the old data folder is kept whole.
- **Security suggestions in Doctor.** With the servers running, Doctor says when MySQL's root has no
  password and when MySQL or Apache answer other computers on the network. They are suggestions, not faults:
  that is how XAMPP ships. "Set a password…" makes one up, gives it to root, saves it under Config and writes
  it to phpMyAdmin's config. "This PC only" binds MySQL to 127.0.0.1 in `my.ini`.
- **Extras: Composer, WP-CLI and Node.js.** Versions › Extras… (a page in the Modern layout) installs them
  into `tools\` in the XAMPP folder and gets the newest version later. The Terminal button on a site has them
  on its path, beside PHP and MySQL. Windows' own PATH is not changed.
- **A CMS button.** The panel has a new CMS button. Its window lists the local sites that run WordPress, Joomla
  or Drupal, with their version and buttons for the admin pages, the site, the editor and a terminal, and it
  sets up new ones and deletes old ones.
- **New WordPress site, in one go.** CMS › New site: type a name and press Install, and the panel downloads
  WordPress from wordpress.org and checks it against the published checksum, unpacks it, creates the database
  and a database user that can reach that database and nothing else, writes `wp-config.php` with fresh secret
  keys, runs WordPress's own installer with XAMPP's PHP, and adds the site with its `https://name.test`
  address and certificate. MySQL and Apache are started when they were stopped.
- **Joomla and Drupal too.** Choose the system in the same window. For these the panel does everything up to
  the system's own installer: the download, the database and its user, and the address. The last page shows
  the database details to copy and opens the installer. It also says what that installer needs on XAMPP, such
  as the `gd` extension for Drupal.
- **Any version, including unfinished ones.** The version list has the latest release, the release candidate
  or beta of the next one when it is out, and the newest release of the previous branches; WordPress also
  offers its nightly build. It says which PHP the version needs and which one you run.
- **Your language.** WordPress is installed in the language you pick; the list starts on the panel's own.
- **Every step is shown, and a failed one is undone.** The window lists the steps with what each did. If one
  fails it stops there, says why in red, and removes the folder, database and user it had made. An existing
  database, database user or non-empty folder is never touched: the setup refuses to start instead.
- **The logins, once.** When it is done the window shows the logins with Copy buttons, and saves them to
  `.local-login.txt` in the site's folder, which a rule in `.htaccess` keeps browsers out of.
- **Delete a site.** Each site in the CMS window has Delete. It first says exactly what goes: the folder, the
  database, the database user when it can reach that database only, and the address. The names come from the
  system's own config file. A copy of the database is saved to `mysql_dumps` before it is dropped, and the
  files are deleted last, so a delete that stops halfway never leaves a site without its files. The XAMPP
  folder, `htdocs` itself and drive roots are never deleted.
- **Admin pages from Sites.** A site whose folder holds one of the three systems also gets a button to its
  admin pages in the Sites list. A system you set up by hand shows in both places once its folder is one of
  your sites.

## [0.5.0] - 2026-11-25

### Added

- **Updates for the installed PHP, MariaDB, Mailpit and Xdebug are announced.** At startup, and once a day
  while the panel stays open, it asks the release feeds for newer builds of what is installed ("An update for
  PHP 8.5 is available: 8.5.13"). What it finds shows as a count on the Versions button, as a clickable
  "↑ 8.5.13" next to the version on the module's row, in the tray icon's tooltip and menu, and as one line in
  the log; installing it clears the notice. A newer Xdebug is marked on the PHP button, where it is installed.
  A whole new PHP branch (8.6, 9.0) is news, not an update: the log says it once per branch, after that it
  only stays in the Versions tooltip. All of it follows the existing "Check for new versions" setting and
  stays silent when offline.
- **"Update to 8.5.13" on the active row.** In Versions, the active PHP and MariaDB rows get an update button
  when their own branch or series has a newer build; one click downloads, verifies and installs it, and the
  build it replaces stays installed to switch back to.
- **"Remove the previous one?" after an update.** When an update stays within the branch (8.5.12 to 8.5.13),
  Versions asks whether to remove the build it replaced, since the new one likely fixes bugs or security
  issues in it. For MariaDB the question says that the old build's copy of the databases goes with it.
- **Old builds are easier to clean up.** In Versions, a parked build shows the disk space its folder takes,
  and one that has a newer build of its own branch installed is marked "replaced by 8.5.13".
- **Start all and Stop all**, in the header of the module list and in the tray menu. Start all starts the
  modules ticked as Autostart in Config, or Apache and MySQL when none is ticked.
- **Pretend PC and screenshot tool**, built like SpaceSharp's. `XamppControl.exe --mock` runs the panel against
  a made-up XAMPP in the temp folder; nothing on the PC is started, stopped, downloaded or saved.
  `--scene <name> --shot <file.png>` poses one of 42 scenes on it (the main window in every state, several
  PHP and MariaDB versions installed side by side, a download in progress, the options windows, the dialogs),
  captures the window off the screen with its title bar, and exits; `tools\screenshots.ps1` takes them, and
  accepts wildcards such as `versions*`. See `docs/screenshots.md`.

### Changed

- **Netstat, redesigned.** One entry per program instead of one row per socket, with its ports as labels and
  a detail pane beside the list: path, ports, addresses, who can reach it, and the actions (open in the
  browser, show in folder, copy, end process). XAMPP's programs come first, Windows' own stay folded away
  until asked for, and the list only redraws when something changed. MariaDB's entry has "Open phpMyAdmin".
- **Logs, redesigned.** All log files sit in a side list, each with a badge counting its errors (or warnings)
  from the last 24 hours, so you see which log to open. Lines are split into time, a colored level and the
  message instead of one raw string; errors are tinted, routine notices grayed. A "Problems" switch hides
  everything but warnings and errors. A timeline above the lines shows when they were written, red where
  there were errors, and a click on a bar jumps there. "Follow" keeps the newest line in view and can be
  switched off to read in peace.
- **Databases, redesigned.** The same shape as Netstat: a searchable list with a size bar per database, and
  the chosen one beside it with its table count, size, collation and last export. Export, import, "Open in
  phpMyAdmin" and Drop live in that pane instead of three buttons on every row. Drop still takes two clicks,
  and now says what it deletes right above the button. XAMPP's own `phpmyadmin` database and empty ones are
  labeled and grayed, so yours stand out.
- **phpMyAdmin with Apache stopped.** "Open in phpMyAdmin" in Databases and Netstat offers to start Apache
  first when it isn't running, then opens the page.
- **A new icon.** Three floating slabs with a green status light: the stack (Apache, MariaDB, PHP), running.
  It no longer looks like XAMPP's own orange square, so the two can sit side by side on the taskbar. Sizes of
  32 px and below use a simplified drawing.
- **A website.** `site/` holds a multi-page site for GitHub Pages: the tour, every feature, the download with
  the newest release, the changelog, the reference, and step-by-step guides for the XAMPP errors people search
  for (MySQL shutdown unexpectedly, port 80 in use, changing the PHP version, HTTPS on localhost). It is built
  from the README, `docs/guides` and this changelog by `site/build.py`, so nothing is written twice, and
  published from its own branch.
- **New README and brand images.** The README walks through the features with real screenshots;
  `tools\screenshots.ps1` takes that showcase set by default, in the light theme (`-Set all` for every
  scene). The header and the social preview are built around the main window's screenshot by
  `tools\brand.ps1`, from the pages in `docs\brand`.
- **New icons, drawn for the panel.** A two-tone set of its own: line work in the text color over a soft wash
  of the panel's orange, with its own pictures (a hex nut for Config, linked nodes for Netstat, a lifebuoy
  for Help, a power button for Quit). Config has a "Two-tone icons" box; unticked, they are plain line icons.

### Fixed

- **Main buttons are the panel's orange everywhere.** The main button of a dialog or pane could show in the
  Windows accent color (blue) until the mouse was over it.

## [0.4.0] - 2026-11-16

### Added

- **Start menu shortcut.** Config has a "Show in the Start menu" box. It adds a shortcut for the current user, so
  typing "XAMPP" in Windows search finds the panel, and removes it again when unticked. If the exe is moved, the
  shortcut is pointed at the new place the next time the panel starts.
- **Languages.** The panel can be translated. Every text lives in one JSON file per language in `Lang/`; English
  and Norwegian Bokmål ship with it, and Config has a Language box (it follows Windows by default and switches
  open windows at once). A translation can be tried by dropping a `<code>.json` into a `lang` folder next to the
  exe, without building. `docs/translating.md` explains how to add a language. The log stays in English in every
  language, so bug reports read the same.

### Changed

- Texts with counts ("1 table", "3 tables") and sentences with values are single translatable entries instead of
  glued fragments; tests fail when a text used in the app is missing from `Lang/en.json` or a translation's
  placeholders differ from English.

## [0.3.2] - 2026-11-04

### Fixed

- Xdebug install failed with "PECL lists no stable Xdebug release": the version list now comes from the
  downloads.php.net folder the zips live in, and the newest version that has a build for your PHP branch is
  picked (a brand-new PHP branch gets the previous Xdebug instead of a download error).

## [0.3.1] - 2026-11-03

### Added

- **Update from the panel.** The What's new window has an "Install and restart" button: it downloads the
  release's signed zip, checks its SHA-256 against the published checksum, swaps `XamppControl.exe` after the
  panel closes and starts the new version. Settings and XAMPP are untouched. Running modules keep running.
- **About window.** Version, build date, runtime, exe location, a "Check for updates" button, links to GitHub,
  releases, the issue form and the license, and "Copy build details" for bug reports. Opens from the ⓘ button in
  the header.
- **Clear message without XAMPP.** When no XAMPP is found, a window lists the folders that were checked and offers
  to download XAMPP, choose its folder, or continue; the panel also shows a banner with the same choices until a
  folder is set.

### Changed

- **New icon.** The panel has its own server-rack icon (exe, window, tray and header) instead of borrowing
  XAMPP's; `tools\Get-XamppIcon.ps1` is gone.
- Built on Avalonia 12 (was 11.3). No visible change; text boxes use the new `PlaceholderText` property and the
  clipboard calls the new extension methods.

## [0.3.0] - 2026-11-02

### Added

- **Logs window.** Follows Apache, PHP and MariaDB log files live, like `tail -f`, with a filter box and errors and
  warnings colored. Rotated or cleared files are picked up again.
- **One admin prompt per session.** The first action that needs admin rights (starting or stopping a Windows
  service, the hosts file) starts a small elevated helper that serves the rest of the session, so you answer the
  UAC prompt once instead of every time. If you decline, that action is canceled and later ones ask one by one,
  as before.
- **Crash reports.** An error the panel can't recover from now shows a window with the details, buttons to copy
  them and open an issue, and the choice to keep running or quit. The report is also saved to `crash.log` in the
  settings folder.
- **Quit asks about running modules.** Closing the panel with Apache or MySQL running offers to stop them cleanly
  first or leave them running.
- **Databases window.** Lists the databases on the running server with table counts and sizes, exports any of
  them to a timestamped `.sql` dump in `xampp\mysql_dumps` (routines, events and triggers included), imports a
  `.sql` file into a new or existing database, and drops databases after a second click.
- **Xdebug button.** The PHP window installs the Xdebug build that matches the active PHP from PECL, turns it on
  (debug mode, start on request, port 9003) or off, and offers newer builds when PECL has one.
- **Mailpit mail catcher.** The Versions window installs Mailpit into `xampp\mailpit` and sets `sendmail_path`
  in `php.ini`, so `mail()` delivers to it. A Mailpit module row starts and stops it; Admin opens the inbox at
  `http://localhost:8025`. Its ports are in Service and Port Settings.
- **Port conflict fixes.** When a module can't start because another program holds its port, a dialog offers to
  end that program, stop IIS when Windows holds the port, or move Apache to 8080/4433 (or MySQL to 3307) with the
  config files and the panel's settings updated.
- **Editor and Terminal per site.** The Sites window opens a site's folder in the configured editor or in a
  command prompt with `php` and `mysql` on PATH.
- **Netstat redesigned.** A filter box (port, address, PID, program or service), "XAMPP only" and IPv6 toggles,
  Pause, sortable columns, and tiles for the socket count, XAMPP's sockets and blocked XAMPP ports. Each row names
  what the port is for (Apache, MySQL, HTTP, Remote Desktop...), who can reach it, and warns when a foreign program
  blocks a stopped module; Open, Folder, Copy and End buttons act on the row.
- **Tests.** An xUnit project (`tests/XamppControl.Tests`) covers the release-feed parsing, `php.ini` editing,
  the virtual host and hosts-file blocks, port rewriting and the version parsing; CI and the release script run it.

## [0.2.1] - 2026-10-28

### Added

- **What's new window.** The update link in the header opens the release notes of every version since the one
  you have, newest first, with a button to the download page.
- `SECURITY.md`: how to report a vulnerability privately, and what counts.

### Changed

- Releases are code-signed with a Certum certificate. They are built, signed and uploaded as drafts on the
  maintainer's PC (`tools/release.ps1`); GitHub Actions now only checks that each push builds.
- The README covers signing, security reports and the update notice, and has a new social preview image.

## [0.2.0] - 2026-10-28

### Added

- **Sites window.** Gives each project its own address, such as `https://myproject.test`. Apply writes the
  virtual hosts to a marked block in `httpd-vhosts.conf`, tests the config with `httpd -t` (and puts every file
  back if Apache rejects it), adds the names to the Windows hosts file, and restarts Apache.
- **Trusted HTTPS for local sites.** A certificate authority that exists only on your computer issues a
  certificate for localhost and every site, and Windows is asked to trust it, so Chrome and Edge show the
  padlock.
- **PHP window.** Edits the common `php.ini` values (memory limit, upload and post size, time limits, input
  vars, display errors, time zone) and turns extensions on and off. The previous file is kept as `php.ini.bak`.
- **FileZilla Server upgrade.** The Versions window runs the official FileZilla Server 1.x installer you
  downloaded, replacing XAMPP's FileZilla 0.9.41 from 2012. The FileZilla row then starts, stops and
  administers the new server.
- **Light and dark theme.** Follows Windows by default; choose Light or Dark in Config, or use the sun/moon
  button in the header.
- **Tray icon.** Shows which modules run and starts or stops them from its menu. Minimizing hides the panel to
  the tray (can be turned off in Config).
- **Update notice.** Checks GitHub for a newer release on startup and shows a link in the header.
- **Config check before Apache starts.** `httpd -t` runs first, so a broken configuration is named in the log
  instead of Apache stopping right after it starts.

### Changed

- The Config window is more compact, with the options in two columns, and scrolls on short screens.
- The side buttons are evenly spaced and the module rows share the card's height.
- The Versions window is now called "Versions".
- Code follows the project's coding standards (`CODING_STANDARDS.md`) throughout.

### Fixed

- Autostart no longer tries to start modules that aren't installed.
- Versions written with commas (FileZilla Server's `1, 12, 6, 0`) are read correctly.
- Edits to `httpd.conf` and `php.ini` keep files saved in the Windows code page intact.

## [0.1.0] - 2026-10-27

First release: the XAMPP-style panel with clean MySQL/MariaDB shutdown, explained startup failures, a port
conflict finder, Netstat, XAMPP-style configuration, and installing, switching and rolling back PHP and
MariaDB versions.

[1.0.1]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v1.0.1
[1.0.0]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v1.0.0
[0.5.0]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.5.0
[0.4.0]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.4.0
[0.3.2]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.3.2
[0.3.1]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.3.1
[0.3.0]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.3.0
[0.2.1]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.2.1
[0.2.0]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.2.0
[0.1.0]: https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases/tag/v0.1.0
