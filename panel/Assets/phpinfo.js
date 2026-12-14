// Rebuilds PHP's own phpinfo() page in the panel's style: PHP's markup stays the source of every value; this
// script only rearranges it into a top bar, a list of sections and one card per section, and adds the search.
(function () {
  var source = document.querySelector('div.center');
  if (!source) { return; }
  var text = window.PANEL_TEXT || {};
  function t(key, fallback) { return text[key] || fallback; }
  function el(tag, cls, content) {
    var node = document.createElement(tag);
    if (cls) { node.className = cls; }
    if (content !== undefined) { node.textContent = content; }
    return node;
  }

  // PHP's page: a title table, a table of general facts, then h1 groups with an h2 and tables per module.
  var groups = [{ title: t('general', 'General'), sections: [] }];
  var current = { title: t('summary', 'Summary'), id: 'summary', tables: [] };
  groups[0].sections.push(current);
  var version = '';
  Array.prototype.slice.call(source.children).forEach(function (node) {
    if (node.tagName === 'H1') {
      var heading = node.textContent.trim();
      if (/^PHP Version/i.test(heading)) { version = heading.replace(/^PHP Version\s*/i, ''); return; }
      groups.push({ title: heading, sections: [] });
      current = null;
    } else if (node.tagName === 'H2') {
      var anchor = node.querySelector('a[name]');
      current = { title: node.textContent.trim(), tables: [],
        id: anchor ? anchor.getAttribute('name') : 'section_' + Math.random().toString(36).slice(2) };
      groups[groups.length - 1].sections.push(current);
    } else if (node.tagName === 'TABLE') {
      var title = node.querySelector('h1.p');
      if (title) { version = title.textContent.replace(/^PHP Version\s*/i, '').trim(); return; }
      if (!current) {
        current = { title: groups[groups.length - 1].title, id: 'group_' + groups.length, tables: [] };
        groups[groups.length - 1].sections.push(current);
      }
      current.tables.push(node);
    }
  });

  function fact(name) {
    var rows = groups[0].sections[0].tables.length ? groups[0].sections[0].tables[0].rows : [];
    for (var i = 0; i < rows.length; i++) {
      if (rows[i].cells.length > 1 && rows[i].cells[0].textContent.trim() === name) {
        return rows[i].cells[1].textContent.trim();
      }
    }
    return '';
  }

  // On and Off read faster as chips.
  function chips(table) {
    Array.prototype.forEach.call(table.querySelectorAll('td.v'), function (cell) {
      var value = cell.textContent.trim();
      var state = /^(On|enabled|Enabled|active|yes|Yes)$/.test(value) ? 'on'
        : /^(Off|disabled|Disabled|no|No)$/.test(value) ? 'off' : '';
      if (state && !cell.children.length) {
        cell.textContent = '';
        cell.appendChild(el('span', 'chip ' + state, value));
      }
    });
  }

  var bar = el('div', 'bar');
  // The panel's icon, handed over as a data address; a plain orange square without it.
  var logo = el(window.PANEL_ICON ? 'img' : 'span', 'logo');
  if (window.PANEL_ICON) { logo.src = window.PANEL_ICON; logo.alt = ''; }
  bar.appendChild(logo);
  var wordmark = el('span', 'wm');
  wordmark.appendChild(document.createTextNode('Modern '));
  wordmark.appendChild(el('em', '', 'XAMPP'));
  wordmark.appendChild(document.createTextNode(' Control Panel'));
  bar.appendChild(wordmark);
  bar.appendChild(el('span', 'sep', '›'));
  bar.appendChild(el('span', 'page', t('title', 'PHP info')));
  bar.appendChild(el('span', 'grow'));
  var search = el('input');
  search.type = 'search';
  search.placeholder = t('search', 'Search settings and values…');
  bar.appendChild(search);
  bar.appendChild(el('span', 'hint', '/'));
  var foldButton = el('button', '', t('collapse', 'Collapse all'));
  bar.appendChild(foldButton);
  var themeButton = el('button', '', t('theme', 'Light / dark'));
  bar.appendChild(themeButton);
  if (window.PANEL_RAW) {
    // PHP's own page, untouched, lies beside this one.
    var raw = el('a', 'btn', t('raw', 'Original'));
    raw.href = window.PANEL_RAW;
    bar.appendChild(raw);
  }

  var shell = el('div', 'shell');
  var nav = el('nav');
  var main = el('main');
  shell.appendChild(nav);
  shell.appendChild(main);

  var hero = el('div', 'hero');
  hero.appendChild(el('h1', '', 'PHP ' + version));
  hero.appendChild(el('p', '', fact('Server API')));
  main.appendChild(hero);
  var facts = el('div', 'facts');
  [['Loaded Configuration File', t('ini', 'php.ini')], ['System', t('system', 'System')],
   ['Thread Safety', t('threads', 'Thread safety')], ['Zend Extension Build', t('build', 'Build')]].forEach(function (pair) {
    var value = fact(pair[0]);
    if (value) {
      var card = el('div', 'fact');
      card.appendChild(el('b', '', pair[1]));
      card.appendChild(el('span', '', value));
      facts.appendChild(card);
    }
  });
  main.appendChild(facts);

  // What people look up most, read from PHP's own tables.
  function directive(name) {
    var cells = source.querySelectorAll('td.e');
    for (var i = 0; i < cells.length; i++) {
      if (cells[i].textContent.trim() === name && cells[i].nextElementSibling) {
        return cells[i].nextElementSibling.textContent.trim();
      }
    }
    return '';
  }
  function isOn(value) { return /^(on|1|yes|enabled)$/i.test(value); }
  var versions = window.PANEL_MODULES || {};
  function versionOf(name) {
    for (var key in versions) {
      if (key.toLowerCase() === name.toLowerCase()) { return versions[key] || ''; }
    }
    return null;
  }
  var xdebug = versionOf('xdebug');
  var opcache = isOn(directive('opcache.enable'));
  var quick = el('div', 'facts quick');
  [[t('memory', 'Memory limit'), directive('memory_limit'), 'max_execution_time ' + directive('max_execution_time'), ''],
   [t('uploads', 'Uploads'), directive('upload_max_filesize'), 'post_max_size ' + directive('post_max_size'), ''],
   ['OPcache', opcache ? t('on', 'On') : t('off', 'Off'), 'opcache.enable', opcache ? 'ok' : 'off'],
   ['Xdebug', xdebug === null ? t('notLoaded', 'Not loaded') : xdebug,
     xdebug === null ? '' : 'xdebug.mode ' + directive('xdebug.mode'), xdebug === null ? 'off' : 'ok'],
   [t('errors', 'Errors'), isOn(directive('display_errors')) ? t('shown', 'Shown') : t('hidden', 'Hidden'),
     'display_errors', '']].forEach(function (item) {
    if (!item[1]) { return; }
    var card = el('div', 'fact ' + item[3]);
    card.appendChild(el('b', '', item[0]));
    card.appendChild(el('strong', '', item[1]));
    if (item[2]) { card.appendChild(el('small', '', item[2])); }
    quick.appendChild(card);
  });
  main.insertBefore(quick, facts);
  facts.className = 'facts wide';
  var extensions = el('div', 'exts');
  main.appendChild(extensions);

  var cards = [];
  groups.forEach(function (group) {
    if (!group.sections.length) { return; }
    nav.appendChild(el('h6', '', group.title));
    group.sections.forEach(function (section) {
      var rows = 0;
      var card = el('section');
      card.id = section.id;
      var heading = el('h2', '', section.title);
      var moduleVersion = versionOf(section.title);
      if (moduleVersion && moduleVersion !== version) { heading.appendChild(el('small', '', moduleVersion)); }
      heading.addEventListener('click', function () { card.classList.toggle('shut'); });
      card.appendChild(heading);
      section.tables.forEach(function (table) {
        table.removeAttribute('width');

        // A local value that differs from the master value was changed for this request or folder.
        // Only PHP's Directive / Local Value / Master Value tables count; extensions have other three-column ones.
        var top = table.rows[0];
        var hasMaster = top && top.cells.length === 3 && /master/i.test(top.cells[2].textContent);
        Array.prototype.forEach.call(table.rows, function (row) {
          if (hasMaster && row.cells.length === 3 && row.cells[0].className === 'e'
              && row.cells[1].textContent.trim() !== row.cells[2].textContent.trim()) {
            row.className = 'diff';
            row.cells[0].setAttribute('data-diff', t('differs', '≠ master'));
          }
        });
        chips(table);
        rows += table.rows.length;
        card.appendChild(table);
      });
      main.appendChild(card);
      var link = el('a', '', section.title);
      link.href = '#' + section.id;
      var count = el('small', '', String(rows));
      link.appendChild(count);
      nav.appendChild(link);
      cards.push({ card: card, link: link, count: count, total: rows, title: section.title });
    });
  });
  // Every loaded extension as a chip; the ones with a section of their own jump to it.
  var names = Object.keys(versions).sort(function (a, b) { return a.toLowerCase().localeCompare(b.toLowerCase()); });
  if (names.length) {
    var extensionsTitle = el('h3', '', t('extensions', 'Loaded extensions') + ' ');
    extensionsTitle.appendChild(el('small', '', '(' + names.length + ')'));
    extensions.appendChild(extensionsTitle);
    var list = el('div');
    names.forEach(function (name) {
      var target = cards.filter(function (item) { return item.title.toLowerCase() === name.toLowerCase(); })[0];
      var chip = el(target ? 'a' : 'span', '', name);
      if (target) { chip.href = '#' + target.card.id; }
      list.appendChild(chip);
    });
    extensions.appendChild(list);
  } else {
    extensions.style.display = 'none';
  }

  var none = el('p', 'none', t('none', 'Nothing matches.'));
  main.appendChild(none);
  main.appendChild(el('footer', '', t('footer', 'Made from PHP\'s own phpinfo() by Modern XAMPP Control Panel.')));

  document.body.insertBefore(shell, document.body.firstChild);
  document.body.insertBefore(bar, shell);
  document.title = 'PHP ' + version + ' · ' + t('title', 'PHP info');

  // Search: rows that hold the words stay, sections without any are hidden.
  function unmark(root) {
    Array.prototype.forEach.call(root.querySelectorAll('mark'), function (mark) {
      mark.replaceWith(document.createTextNode(mark.textContent));
    });
    root.normalize();
  }
  function markIn(cell, needle) {
    var walker = document.createTreeWalker(cell, NodeFilter.SHOW_TEXT);
    var nodes = [];
    while (walker.nextNode()) { nodes.push(walker.currentNode); }
    nodes.forEach(function (node) {
      var at = node.nodeValue.toLowerCase().indexOf(needle);
      if (at < 0) { return; }
      var hit = node.splitText(at);
      hit.splitText(needle.length);
      var mark = document.createElement('mark');
      hit.parentNode.replaceChild(mark, hit);
      mark.appendChild(hit);
    });
  }
  function filter() {
    var needle = search.value.trim().toLowerCase();
    var shown = 0;
    cards.forEach(function (entry) {
      unmark(entry.card);
      var matches = 0;
      var inTitle = needle && entry.card.firstChild.textContent.toLowerCase().indexOf(needle) >= 0;
      Array.prototype.forEach.call(entry.card.querySelectorAll('tr'), function (row) {
        if (row.querySelector('th')) { return; }
        var keep = !needle || inTitle || row.textContent.toLowerCase().indexOf(needle) >= 0;
        row.classList.toggle('gone', !keep);
        if (keep) {
          matches++;
          if (needle && !inTitle) { Array.prototype.forEach.call(row.cells, function (cell) { markIn(cell, needle); }); }
        }
      });
      var visible = !needle || matches > 0;
      entry.card.classList.toggle('gone', !visible);
      if (needle && visible) { entry.card.classList.remove('shut'); }
      entry.link.classList.toggle('gone', !visible);
      entry.count.textContent = needle ? String(matches) : String(entry.total);
      if (visible) { shown++; }
    });
    none.classList.toggle('show', shown === 0);
    facts.style.display = quick.style.display = needle ? 'none' : '';
    extensions.style.display = needle || !names.length ? 'none' : '';
  }
  search.addEventListener('input', filter);
  document.addEventListener('keydown', function (event) {
    if (event.key === '/' && document.activeElement !== search) { event.preventDefault(); search.focus(); }
    if (event.key === 'Escape' && document.activeElement === search) { search.value = ''; filter(); search.blur(); }
  });

  var isFolded = false;
  foldButton.addEventListener('click', function () {
    isFolded = !isFolded;
    cards.forEach(function (item) { item.card.classList.toggle('shut', isFolded); });
    foldButton.textContent = isFolded ? t('expand', 'Expand all') : t('collapse', 'Collapse all');
  });

  // The list on the left follows the page.
  var spy = new IntersectionObserver(function (entries) {
    entries.forEach(function (entry) {
      if (!entry.isIntersecting) { return; }
      cards.forEach(function (item) { item.link.classList.toggle('on', item.card === entry.target); });
    });
  }, { rootMargin: '-60px 0px -75% 0px' });
  cards.forEach(function (item) { spy.observe(item.card); });

  themeButton.addEventListener('click', function () {
    var root = document.documentElement;
    root.setAttribute('data-theme', root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark');
  });
})();
