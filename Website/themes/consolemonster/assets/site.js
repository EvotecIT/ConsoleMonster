// ConsoleMonster site behaviour: the theme switch, header navigation, code blocks (copy and highlighting) and tabs.
// Frames, tier switches, width controls and replays live in frames.js.
(function () {
  'use strict';

  var root = document.documentElement;

  // <lang-choice> Which language a switch shows: the reader's choice when the example has it, otherwise the other C# style
  // for a C# reader, otherwise the first language the example has; the languages it lacks cannot be chosen. The reader's choice itself is kept for the next example that
  // has it. Kept free of the page so tools/SiteFrames.Tests can run it.
  function langChoice(preferred, available) {
    var has = function (name) { return available.indexOf(name) >= 0; };
    var sibling = { csharp: 'csharp-fluent', 'csharp-fluent': 'csharp' }[preferred];
    var lang = has(preferred) || !available.length ? preferred : has(sibling) ? sibling : available[0];
    return { lang: lang, unavailable: { powershell: available.length > 0 && !has('powershell'), csharp: available.length > 0 && !has('csharp'), 'csharp-fluent': available.length > 0 && !has('csharp-fluent') } };
  }
  // </lang-choice>
  // On a narrow screen the docs contents sit above the page, so they start closed; the page comes first.
  if (window.matchMedia('(max-width: 860px)').matches) {
    document.querySelectorAll('.cm-docs__menu[open]').forEach(function (menu) { menu.removeAttribute('open'); });
  }
  document.querySelectorAll('[data-cm-theme-toggle]').forEach(function (button) {
    button.addEventListener('click', function () {
      var next = root.dataset.theme === 'dark' ? 'light' : 'dark';
      root.dataset.theme = next;
      try { localStorage.setItem('cm-theme', next); } catch (e) { /* storage unavailable */ }
    });
  });

  // Header navigation: each group button discloses its panel. On wide screens one panel is open at a time, and Escape,
  // a click outside or tabbing away closes it; arrow keys move between the destinations. The phone sheet shows every group.
  var header = document.querySelector('[data-cm-header]');
  var compact = window.matchMedia('(max-width: 960px)');
  if (header) {
    var groups = Array.prototype.slice.call(header.querySelectorAll('[data-cm-navgroup]'));
    var triggerOf = function (group) { return group.querySelector('.cm-navgroup__trigger'); };
    var setOpen = function (group, open) { triggerOf(group).setAttribute('aria-expanded', open ? 'true' : 'false'); };
    var closeAll = function (except) { groups.forEach(function (group) { if (group !== except) setOpen(group, false); }); };
    groups.forEach(function (group) {
      var trigger = triggerOf(group);
      var links = Array.prototype.slice.call(group.querySelectorAll('.cm-navitem__link'));
      trigger.addEventListener('click', function () {
        if (compact.matches) return;
        var open = trigger.getAttribute('aria-expanded') !== 'true';
        if (!compact.matches) closeAll(group);
        setOpen(group, open);
      });
      trigger.addEventListener('keydown', function (event) {
        if (event.key !== 'ArrowDown' || compact.matches || !links.length) return;
        event.preventDefault();
        closeAll(group);
        setOpen(group, true);
        links[0].focus();
      });
      group.addEventListener('keydown', function (event) {
        var index = links.indexOf(document.activeElement);
        if (event.key === 'Escape' && !compact.matches && trigger.getAttribute('aria-expanded') === 'true') {
          setOpen(group, false);
          trigger.focus();
        } else if (index >= 0 && !compact.matches && /^Arrow(Left|Right|Up|Down)$/.test(event.key)) {
          event.preventDefault();
          var step = event.key === 'ArrowLeft' || event.key === 'ArrowUp' ? -1 : 1;
          links[(index + step + links.length) % links.length].focus();
        }
      });
      group.addEventListener('focusout', function (event) {
        if (!compact.matches && event.relatedTarget && !group.contains(event.relatedTarget)) setOpen(group, false);
      });
    });
    document.addEventListener('click', function (event) {
      if (!compact.matches && !header.contains(event.target)) closeAll(null);
    });
    var reset = function () { groups.forEach(function (group) {
      setOpen(group, compact.matches);
      triggerOf(group).disabled = compact.matches;
    }); };
    if (compact.addEventListener) compact.addEventListener('change', reset);
    reset();
    var toggle = document.getElementById('cm-nav-toggle');
    document.addEventListener('keydown', function (event) {
      if (event.key === 'Escape' && toggle && toggle.checked) { toggle.checked = false; toggle.focus(); }
    });
  }

  // Syntax highlighting with the self-hosted Prism, loaded the first time a page has code. Each block's grammar and the
  // grammars it extends are loaded explicitly, in order, before the block is highlighted (the autoloader's deferred
  // re-highlight is not relied on: it never ran for C#, whose grammar first needs clike).
  var PRISM = '/assets/prism/';
  var ALIAS = { cs: 'csharp', 'c#': 'csharp', ps1: 'powershell', pwsh: 'powershell', sh: 'bash', shell: 'bash', terminal: 'bash', html: 'markup', xml: 'markup', yml: 'yaml' };
  var NEEDS = { csharp: ['clike'], 'xml-doc': ['markup'] };
  var PLAIN = { text: true, none: true, plaintext: true, txt: true };
  // Prism's PowerShell grammar has no token for parameters (-Title, -Scope); ConsoleMonster's own highlighter colours
  // them as keys. Operators such as -eq and -join keep their own token.
  var EXTEND = {
    // Prism's bash grammar colours flags and builtins, but not other commands (dotnet, git): the first word of a command
    // line or after && ; | is coloured as a function, like a cmdlet in PowerShell.
    bash: function (p) {
      if (p.languages.bash && !p.languages.bash['cm-command']) {
        p.languages.insertBefore('bash', 'function', {
          'cm-command': { pattern: /(^|[;&|]\s*|&&\s*)[A-Za-z][\w.-]*(?=\s|$)/m, lookbehind: true, alias: 'function' }
        });
      }
    },
    powershell: function (p) {
      if (p.languages.powershell && !p.languages.powershell.parameter) {
        p.languages.insertBefore('powershell', 'operator', {
          parameter: { pattern: /(^|[\s(\[{,;|=])-(?![ci]?(?:and|x?or|as|not(?:contains|in|like|match)?|contains|in|like|match|eq|ge|gt|le|lt|ne|is(?:not)?|band|bnot|bor|bxor|join|split|replace|f|shl|shr)\b)[a-z]\w*/i, lookbehind: true }
        });
        // A keyword is a whole word: Prism's \b also matches inside hyphenated names, colouring filter in fleet-filter
        // and process in process-monitor.
        var keyword = p.languages.powershell.keyword;
        if (keyword instanceof RegExp) {
          p.languages.powershell.keyword = { pattern: new RegExp('(^|[^\\w$-])(?:' + keyword.source + ')(?![\\w-])', keyword.flags), lookbehind: true };
        }
      }
    }
  };
  var prismReady = null;
  var grammars = {};
  // Prism components load by fixed URLs, so they carry the page's content version (meta cm-runtime) like frame bundles.
  var runtime = document.querySelector('meta[name="cm-runtime"]');
  var runtimeVersion = runtime ? runtime.getAttribute('content') : '';
  function loadScript(src) {
    return new Promise(function (resolve, reject) {
      var script = document.createElement('script');
      script.src = runtimeVersion ? src + (src.indexOf('?') < 0 ? '?' : '&') + 'v=' + runtimeVersion : src;
      script.onload = resolve;
      script.onerror = reject;
      document.head.appendChild(script);
    });
  }
  function prism() {
    if (!prismReady) {
      window.Prism = window.Prism || {};
      window.Prism.manual = true;
      prismReady = window.Prism.highlightElement ? Promise.resolve(window.Prism) : loadScript(PRISM + 'prism-core.js').then(function () { return window.Prism; });
    }
    return prismReady;
  }
  function grammar(lang) {
    if (!grammars[lang]) {
      grammars[lang] = prism().then(function (p) {
        if (p.languages[lang]) return p;
        return Promise.all((NEEDS[lang] || []).map(grammar)).then(function () {
          return p.languages[lang] ? p : loadScript(PRISM + 'components/prism-' + lang + '.min.js').then(function () { return p; });
        });
      });
    }
    return grammars[lang];
  }
  function highlight(code) {
    if (!code || code.dataset.cmHighlighted) return;
    var match = /\blang(?:uage)?-([\w#-]+)/.exec(code.className);
    if (!match) return;
    var lang = ALIAS[match[1].toLowerCase()] || match[1].toLowerCase();
    if (PLAIN[lang]) return;
    code.dataset.cmHighlighted = '1';
    if (lang !== match[1]) code.className = code.className.replace(match[0], 'language-' + lang);
    grammar(lang).then(function (p) {
      if (EXTEND[lang]) EXTEND[lang](p);
      // highlightElement re-reads the text, so a block another script highlighted first is redone with the extension.
      if (p.languages[lang]) p.highlightElement(code);
    }, function () { /* an unknown language stays plain, readable text */ });
  }  window.cmHighlight = highlight;

  // Identifiers in tables (CONSOLEMONSTER_AMBIGUOUS_WIDTH) may break only after an underscore, never inside a word.
  document.querySelectorAll('.cm-prose td > code, .cm-prose th > code').forEach(function (code) {
    var text = code.textContent;
    if (text.indexOf('_') < 1 || code.children.length || /\s/.test(text)) return;
    code.textContent = '';
    text.split('_').forEach(function (part, i, parts) {
      code.appendChild(document.createTextNode(part + (i < parts.length - 1 ? '_' : '')));
      if (i < parts.length - 1) code.appendChild(document.createElement('wbr'));
    });
    code.classList.add('cm-ident');
  });
  // Command pages show a command in use before its syntax: Examples move ahead of Syntax, in the page and its contents.
  var syntax = document.querySelector('.pf-api-docs section#syntax');
  var examples = document.querySelector('.pf-api-docs section#examples');
  if (syntax && examples && syntax.compareDocumentPosition(examples) & Node.DOCUMENT_POSITION_FOLLOWING) {
    syntax.parentNode.insertBefore(examples, syntax);
    document.querySelectorAll('.pf-api-docs a[href="#examples"]').forEach(function (link) {
      var item = link.closest('li');
      var before = item && item.parentNode.querySelector(':scope > li > a[href="#syntax"]');
      if (before) item.parentNode.insertBefore(item, before.parentNode);
    });
  }
  // Markdown fences become the shared code block: a caption with the language and a copy action.
  // dotnet commands (with the cd that goes with them) are fenced as terminal and labelled Terminal; CodeGuard.cs checks the dotnet part.
  var names = { csharp: 'C#', cs: 'C#', powershell: 'PowerShell', ps1: 'PowerShell', json: 'JSON', bash: 'Shell', terminal: 'Terminal', text: 'Text', xml: 'XML', yaml: 'YAML' };
  // Prose code and the examples on the reference pages are set in the shared code block (language, copy).
  document.querySelectorAll('.cm-prose pre > code, .pf-api-docs .type-examples pre > code').forEach(function (code) {
    var pre = code.parentElement;
    if (pre.closest('.cm-code') || pre.classList.contains('cm-screen')) return;
    var match = /language-([\w-]+)/.exec(code.className || pre.className || '');
    var lang = match ? match[1] : 'text';
    if (!match) code.classList.add('language-text');
    var figure = document.createElement('figure');
    figure.className = 'cm-code';
    figure.dataset.lang = lang;
    var bar = document.createElement('figcaption');
    bar.className = 'cm-code__bar';
    var label = document.createElement('span');
    label.className = 'cm-code__lang';
    label.textContent = names[lang] || lang;
    var copy = document.createElement('button');
    copy.type = 'button';
    copy.className = 'cm-code__copy';
    copy.setAttribute('data-cm-copy', '');
    copy.setAttribute('aria-live', 'polite');
    copy.textContent = 'Copy';
    bar.appendChild(label);
    bar.appendChild(copy);
    pre.parentNode.insertBefore(figure, pre);
    figure.appendChild(bar);
    figure.appendChild(pre);
  });
  document.querySelectorAll('pre > code[class*="language-"], pre > code[class*="lang-"]').forEach(highlight);

  document.addEventListener('click', function (event) {
    var button = event.target.closest('[data-cm-copy]');
    if (!button) return;
    var figure = button.closest('.cm-code');
    var full = figure.querySelector('.cm-code__full');
    // A shortened sample copies its full program, which is what compiles and runs.
    var code = full ? full.querySelector('pre') : figure.querySelector('pre');
    // textContent, not innerText: the full program sits in a collapsed <details>, and innerText of unrendered content is empty.
    var text = code ? code.textContent.replace(/\n$/, '') : '';
    var done = function (label) { button.textContent = label; setTimeout(function () { button.textContent = 'Copy'; }, 1600); };
    // Without clipboard access (an insecure origin, a refused permission, an older browser) the code is selected, so
    // Ctrl+C or the context menu copies it; a shortened sample opens its full program first.
    var fallback = function () {
      if (full && !full.open) full.open = true;
      var selection = window.getSelection && window.getSelection();
      if (code && selection) {
        var range = document.createRange();
        range.selectNodeContents(code);
        selection.removeAllRanges();
        selection.addRange(range);
      }
      var copied = false;
      try { copied = document.execCommand && document.execCommand('copy'); } catch (e) { copied = false; }
      done(copied ? 'Copied' : 'Selected: copy with your keyboard');
    };
    if (text && navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).then(function () { done('Copied'); }, fallback);
    } else {
      fallback();
    }
  });

  // Tabs: [data-cm-tabs] holds a .cm-seg with role="tab" buttons (aria-controls) and the panels they show.
  document.querySelectorAll('[data-cm-tabs]').forEach(function (set) {
    // Only this set's own tabs: a tab set can hold another (the hero's paths hold code tabs).
    var tabs = Array.prototype.slice.call(set.querySelectorAll('[role="tab"]')).filter(function (tab) { return tab.closest('[data-cm-tabs]') === set; });
    var select = function (tab, focus) {
      tabs.forEach(function (other) {
        var on = other === tab;
        other.setAttribute('aria-selected', on ? 'true' : 'false');
        other.tabIndex = on ? 0 : -1;
        var panel = document.getElementById(other.getAttribute('aria-controls'));
        if (panel) panel.hidden = !on;
      });
      if (focus) tab.focus();
      set.dispatchEvent(new CustomEvent('cm:tab', { detail: tab, bubbles: true }));
    };
    // An arrow key moves and selects. A tab that names a language stores it first, or the page would go back to the stored one.
    var move = function (tab) {
      if (tab.hasAttribute('data-cm-lang')) setLang(tab.getAttribute('data-cm-lang'));
      select(tab, true);
    };
    tabs.forEach(function (tab, index) {
      tab.cmSelect = select;
      tab.addEventListener('click', function () { select(tab, false); });
      tab.addEventListener('keydown', function (event) {
        var step = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
        if (event.key === 'Home') { event.preventDefault(); move(tabs[0]); }
        else if (event.key === 'End') { event.preventDefault(); move(tabs[tabs.length - 1]); }
        else if (step) { event.preventDefault(); move(tabs[(index + step + tabs.length) % tabs.length]); }
      });
    });
  });

  // The reader's source style, PowerShell, C# or C# fluent: one choice for every page, kept in <html data-lang> (set before the page
  // draws by partials/head.html) and in localStorage when it can be. Try-it switches ([data-cm-lang-switch], a radio
  // group) show the chosen language's code through CSS; tabs that name a language (data-cm-lang, such as the home
  // page's install line) select the matching tab.
  var langs = { powershell: true, csharp: true, 'csharp-fluent': true };
  // The same excerpt in two or three styles (.cm-lang blocks side by side on docs pages) gets a switch of its own.
  var langNames = { powershell: 'PowerShell', csharp: 'C#', 'csharp-fluent': 'C# fluent' };
  document.querySelectorAll('.cm-lang[data-lang="powershell"], .cm-lang[data-lang="csharp"]').forEach(function (first) {
    if (first.closest('.cm-langpair')) return;
    var blocks = [first];
    var order = Object.keys(langNames);
    for (var next = first.nextElementSibling; next && next.matches('.cm-lang') && order.indexOf(next.getAttribute('data-lang')) > order.indexOf(blocks[blocks.length - 1].getAttribute('data-lang')); next = next.nextElementSibling) blocks.push(next);
    if (blocks.length < 2) return;
    var pair = document.createElement('div');
    pair.className = 'cm-langpair';
    pair.innerHTML = '<div class="cm-try__bar"><div class="cm-seg cm-try__lang" role="radiogroup" aria-label="Language" data-cm-lang-switch hidden>' +
      blocks.map(function (block) {
        var name = block.getAttribute('data-lang');
        return '<button type="button" role="radio" aria-checked="false" data-lang="' + name + '" style="--key: var(--cm-s' + (name === 'powershell' ? 3 : 5) + ')">' + langNames[name] + '</button>';
      }).join('') + '</div></div>';
    first.parentNode.insertBefore(pair, first);
    blocks.forEach(function (block) { pair.appendChild(block); });
  });
  var currentLang = function () { return langs[root.dataset.lang] ? root.dataset.lang : 'powershell'; };
  var langTabs = Array.prototype.slice.call(document.querySelectorAll('[role="tab"][data-cm-lang]'));
  // The languages the switch's example has: a Try it block's shown example names them (data-langs); a demo's source or
  // a pair of excerpts has both.
  var sourceScopeSelector = '.cm-langpair, .cm-try__scenario, .cm-demo__source, .cm-reel-sec';
  var sourcePaneSelector = '.cm-lang[data-lang], .cm-try__code[data-lang], .cm-reel__cmd[data-lang], .cm-reel-shortcut__cmds[data-lang]';
  var panesOf = function (scope) {
    return Array.prototype.filter.call(scope.querySelectorAll(sourcePaneSelector), function (pane) {
      return pane.closest(sourceScopeSelector) === scope;
    });
  };
  var languagesOf = function (group) {
    var block = group.closest('.cm-try');
    var shown = block ? Array.prototype.filter.call(block.querySelectorAll('.cm-try__scenario[data-langs]'), function (s) { return !s.hidden; })[0] : null;
    if (shown) return shown.getAttribute('data-langs').split(' ').filter(Boolean);
    var pair = group.closest('.cm-langpair');
    var scope = pair || group.closest(sourceScopeSelector);
    return scope ? panesOf(scope).map(function (pane) { return pane.getAttribute('data-lang'); }) : ['powershell', 'csharp', 'csharp-fluent'];
  };
  var syncLang = function () {
    var lang = currentLang();
    document.querySelectorAll('[data-cm-lang-switch]').forEach(function (group) {
      group.hidden = false;
      var choice = langChoice(lang, languagesOf(group));
      group.querySelectorAll('[role="radio"]').forEach(function (option) {
        var name = option.getAttribute('data-lang');
        var on = name === choice.lang;
        option.setAttribute('aria-checked', on ? 'true' : 'false');
        option.tabIndex = on ? 0 : -1;
        option.disabled = !!choice.unavailable[name];
        if (option.disabled) option.setAttribute('aria-disabled', 'true'); else option.removeAttribute('aria-disabled');
      });
    });
    // Resolve each source independently. Installation snippets may have fewer styles than a complete demo;
    // a remembered fluent choice must not leave those existing snippets blank or alter the stored preference.
    document.querySelectorAll(sourceScopeSelector).forEach(function (scope) {
      var panes = panesOf(scope);
      var choice = langChoice(lang, panes.map(function (pane) { return pane.getAttribute('data-lang'); }));
      panes.forEach(function (pane) {
        var selected = pane.getAttribute('data-lang') === choice.lang;
        pane.hidden = !selected;
        pane.style.display = selected ? (pane.matches('.cm-try__code, .cm-reel-steps, .cm-reel-shortcut__cmds') ? 'grid' : 'block') : 'none';
      });
    });
    langTabs.forEach(function (tab) {
      // C# fluent selects its own tab where a tab set has one (the home page's program), and the C# tab where it does not.
      var fluentTab = lang === 'csharp-fluent' && tab.parentNode.querySelector('[role="tab"][data-cm-lang="csharp-fluent"]');
      var wanted = lang === 'csharp-fluent' && !fluentTab ? 'csharp' : lang;
      if (tab.getAttribute('data-cm-lang') === wanted && tab.getAttribute('aria-selected') !== 'true' && tab.cmSelect) tab.cmSelect(tab, false);
    });
  };
  var setLang = function (lang) {
    if (!langs[lang]) return;
    root.dataset.lang = lang;
    try { localStorage.setItem('cm-lang', lang); } catch (e) { /* storage unavailable: the choice lasts for this page */ }
    syncLang();
    // Code that was hidden is measured again (scroll hints), as after a tab change.
    document.dispatchEvent(new CustomEvent('cm:tab', { detail: null }));
  };
  document.querySelectorAll('[data-cm-lang-switch]').forEach(function (group) {
    var options = Array.prototype.slice.call(group.querySelectorAll('[role="radio"]'));
    options.forEach(function (option, index) {
      // The option already shown does nothing: in an example with one language it is shown without being the reader's choice.
      option.addEventListener('click', function () { if (option.getAttribute('aria-checked') !== 'true') setLang(option.getAttribute('data-lang')); });
      option.addEventListener('keydown', function (event) {
        var step = /^(ArrowRight|ArrowDown)$/.test(event.key) ? 1 : /^(ArrowLeft|ArrowUp)$/.test(event.key) ? -1 : 0;
        if (!step && event.key !== 'Home' && event.key !== 'End') return;
        event.preventDefault();
        var enabled = options.filter(function (candidate) { return !candidate.disabled; });
        var position = enabled.indexOf(option);
        var next = event.key === 'Home' ? enabled[0] : event.key === 'End' ? enabled[enabled.length - 1] : enabled[(position + step + enabled.length) % enabled.length];
        if (!next) return;
        setLang(next.getAttribute('data-lang'));
        next.focus();
      });
    });
  });
  langTabs.forEach(function (tab) {
    tab.addEventListener('click', function () { if (currentLang() !== tab.getAttribute('data-cm-lang')) setLang(tab.getAttribute('data-cm-lang')); });
  });
  syncLang();
  // Choosing another example in a Try it block changes which languages its switch offers.
  document.addEventListener('cm:tab', function (event) { if (event.detail) syncLang(); });

  // Download on a code block saves the whole program under its file name, built from the code on the page, so the file
  // is always the code shown. A PowerShell script gets a byte order mark, which Windows PowerShell 5.1 needs for
  // characters outside ASCII.
  document.querySelectorAll('[data-cm-download]').forEach(function (button) { button.hidden = !window.Blob || !window.URL; });
  document.addEventListener('click', function (event) {
    var button = event.target.closest('[data-cm-download]');
    if (!button) return;
    var figure = button.closest('.cm-code');
    var full = figure.querySelector('.cm-code__full pre');
    var code = full || figure.querySelector('pre');
    var name = button.getAttribute('data-cm-download');
    var text = (code ? code.textContent : '').replace(/\n?$/, '\n');
    if (/\.ps1$/i.test(name)) text = '\ufeff' + text.replace(/\r?\n/g, '\r\n');
    var link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }));
    link.download = name;
    document.body.appendChild(link);
    link.click();
    setTimeout(function () { URL.revokeObjectURL(link.href); link.remove(); }, 1500);
  });

  // The hero's two paths (Everyday and Monster) keep the choice in the URL hash, so a link can open either. The player
  // of the chosen path plays; the other one pauses.
  document.querySelectorAll('[data-cm-paths]').forEach(function (set) {
    var tabs = Array.prototype.slice.call(set.querySelectorAll('[data-cm-path]')).filter(function (tab) { return tab.closest('[data-cm-paths]') === set; });
    var replayOf = function (tab) {
      var panel = document.getElementById(tab.getAttribute('aria-controls'));
      return panel && panel.querySelector('[data-cm-replay]');
    };
    var player = function (tab) {
      var replay = replayOf(tab);
      return replay && replay.__cmPlayer;
    };
    // A path opened from the URL is not a click: its replay asks to autoplay, and the player decides (one per page, none
    // with reduced motion). A click on the switch plays the chosen path.
    var fromUrl = false;
    // Only the address the page opened with counts as not a click; a later change of the hash (a link on the page) is.
    var fromHash = function (initial) {
      var id = (location.hash || '').replace('#', '');
      var tab = tabs.filter(function (t) { return t.getAttribute('data-cm-path') === id; })[0];
      if (tab && tab.getAttribute('aria-selected') !== 'true') { fromUrl = initial === true; tab.click(); fromUrl = false; }
    };
    set.addEventListener('cm:tab', function (event) {
      var chosen = event.detail;
      if (tabs.indexOf(chosen) < 0) return;
      tabs.forEach(function (tab) {
        var p = player(tab);
        var replay = replayOf(tab);
        // A replay that has not loaded yet (its panel was hidden) starts once it mounts.
        if (!p) {
          if (replay && tab === chosen) replay.setAttribute(fromUrl ? 'data-autoplay' : 'data-cm-play', '');
          if (replay && tab !== chosen) { replay.removeAttribute('data-autoplay'); replay.removeAttribute('data-cm-play'); }
          return;
        }
        if (fromUrl) { if (tab !== chosen) p.pause(); return; }
        if (tab === chosen) { if (replay.cmPlay) replay.cmPlay(); else p.play(); } else { p.pause(); }
      });
      var hash = '#' + chosen.getAttribute('data-cm-path');
      if (location.hash !== hash && history.replaceState) history.replaceState(null, '', hash);
    });
    window.addEventListener('hashchange', function () { fromHash(false); });
    fromHash(true);
  });

  // A link to a folded section (an older release in What's new) opens it.
  function openTarget() {
    var id = (location.hash || '').slice(1);
    var target = id && document.getElementById(id);
    if (target && target.tagName === 'DETAILS' && !target.open) { target.open = true; target.scrollIntoView(); }
  }
  openTarget();
  window.addEventListener('hashchange', openTarget);

  // Code never wraps (base.css). A block whose lines run past its width says so in its bar (is-wide), and its right edge
  // fades out until it is scrolled to the end (is-end); is-tall keeps a vertical scrollbar out of the fade. Blocks that
  // skip rendering off screen are measured when they come near, where the browser says so.
  var deferred = !!(Element.prototype.checkVisibility && ('oncontentvisibilityautostatechange' in window));
  function atEnd(pre) { pre.classList.toggle('is-end', pre.scrollLeft + pre.clientWidth >= pre.scrollWidth - 2); }
  function markCode(scope) {
    (scope && scope.querySelectorAll ? scope : document).querySelectorAll('.cm-code').forEach(function (block) {
      // The whole program when it is open (the short sample is hidden then), otherwise the sample.
      var pre = block.querySelector(':scope > .cm-code__full[open] > pre') || block.querySelector(':scope > pre');
      if (!pre || (deferred && !pre.checkVisibility({ contentVisibilityAuto: true }))) return;
      block.classList.toggle('is-wide', pre.scrollWidth > pre.clientWidth + 2);
      pre.classList.toggle('is-tall', pre.scrollHeight > pre.clientHeight + 2);
      atEnd(pre);
    });
  }
  var codeTimer = 0;
  var remark = function () { markCode(document); };
  document.addEventListener('scroll', function (event) {
    var pre = event.target;
    if (pre && pre.matches && pre.matches('.cm-code pre')) atEnd(pre);
  }, { capture: true, passive: true });
  document.addEventListener('contentvisibilityautostatechange', function (event) { if (!event.skipped) markCode(event.target); }, true);
  document.addEventListener('toggle', function (event) { if (event.target.matches && event.target.matches('.cm-code__full, .cm-fold > details')) remark(); }, true);
  document.addEventListener('cm:tab', remark);
  window.addEventListener('resize', function () { clearTimeout(codeTimer); codeTimer = setTimeout(remark, 150); });
  window.addEventListener('load', remark);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(remark);
  remark();
  // Demos page: the category filter (a radio group) shows the cards of one category; without JavaScript every card shows.
  document.querySelectorAll('[data-cm-reel-filter]').forEach(function (group) {
    var grid = group.closest('[data-cm-reels]');
    var options = Array.prototype.slice.call(group.querySelectorAll('[role="radio"]'));
    var pick = function (option, focus) {
      var category = option.getAttribute('data-category');
      options.forEach(function (o) { var on = o === option; o.setAttribute('aria-checked', on ? 'true' : 'false'); o.tabIndex = on ? 0 : -1; });
      grid.querySelectorAll('.cm-reels__grid > li').forEach(function (card) {
        card.hidden = category !== 'all' && card.getAttribute('data-category') !== category;
      });
      // A section left with no cards (showcases or starters) hides with its heading.
      grid.querySelectorAll('.cm-reels__tier').forEach(function (tier) {
        tier.hidden = !tier.querySelector('.cm-reels__grid > li:not([hidden])');
      });
      if (focus) option.focus();
    };
    options.forEach(function (option, index) {
      option.addEventListener('click', function () { pick(option, false); });
      option.addEventListener('keydown', function (event) {
        var step = event.key === 'ArrowRight' || event.key === 'ArrowDown' ? 1 : event.key === 'ArrowLeft' || event.key === 'ArrowUp' ? -1 : 0;
        if (step) { event.preventDefault(); pick(options[(index + step + options.length) % options.length], true); }
      });
    });
    group.hidden = false;
  });

  // A table of three or more columns, or one wider than its place, becomes one block per row on a phone (base.css), where each value needs its column's
  // name. The roles keep it a table for screen readers once its parts are no longer laid out as one.
  document.querySelectorAll('.cm-prose table, .cm-table, .cm-migration-map table, .cm-api-map table').forEach(function (table) {
    var names = Array.prototype.map.call(table.querySelectorAll('thead tr:last-child > *'), function (cell) { return cell.textContent.trim(); });
    if (table.querySelector('[colspan], [rowspan]') || names.length < 2) return;
    if (names.length < 3 && table.scrollWidth <= table.parentElement.clientWidth) return;
    table.classList.add('cm-stack');
    table.setAttribute('role', 'table');
    table.querySelectorAll('thead, tbody').forEach(function (part) { part.setAttribute('role', 'rowgroup'); });
    table.querySelectorAll('thead th').forEach(function (cell) { cell.setAttribute('role', 'columnheader'); });
    table.querySelectorAll('tr').forEach(function (row) { row.setAttribute('role', 'row'); });
    table.querySelectorAll('tbody tr').forEach(function (row) {
      Array.prototype.forEach.call(row.children, function (cell, index) {
        cell.setAttribute('role', cell.tagName === 'TH' ? 'rowheader' : 'cell');
        if (names[index]) cell.setAttribute('data-label', names[index]);
      });
    });
  });

  // Search: one form in a dialog on every page and on /search/ itself. It reads the lists the site build writes (pages and
  // guides, cmdlets, .NET types) when the reader first opens it, so a page that is never searched downloads none of them.
  var searchLists = [
    { title: 'Pages', url: '/search/index.json', limit: 8, map: function (e) { return { title: e.title, text: e.description || e.snippet || '', url: e.url, body: e.searchText || '' }; }, more: '/search/words.json' },
    { title: 'PowerShell commands', url: '/powershell/commands/search.json', limit: 6, map: function (e) { return { title: e.displayName || e.title, text: e.summary || '', url: '/powershell/commands/' + e.slug + '/', body: '' }; } },
    { title: '.NET types', url: '/api/search.json', limit: 6, map: function (e) { return { title: e.displayName || e.title, text: e.summary || '', url: '/api/' + e.slug + '/', body: e.namespace || '' }; } }
  ];
  function plain(text) { return String(text).replace(/\[\[cref:[A-Z]:([^\]]+)\]\]/g, function (_, name) { return name.split('.').pop(); }); }
  function searchJson(url) { return fetch(url).then(function (r) { if (!r.ok) throw new Error(String(r.status)); return r.json(); }); }
  function searchList(list) {
    if (!list.items) {
      list.items = searchJson(list.url).then(function (data) {
        return (Array.isArray(data) ? data : data.items || []).filter(function (e) { return e.title && (e.url || e.slug); }).map(function (e) {
          var entry = list.map(e);
          entry.text = plain(entry.text);
          entry.find = fold(entry.title);
          entry.headings = '';
          entry.rest = fold(entry.text + ' ' + entry.body);
          return entry;
        });
      });
      // A failed download is tried again with the next search.
      list.items.catch(function () { list.items = null; });
    }
    // Each page's headings and the words of its text join the list when they arrive. Results never wait for them: the
    // titles and summaries answer first, and the search on screen runs again once there is more to look through.
    if (list.more && !list.words) {
      list.words = Promise.all([list.items, searchJson(list.more)]).then(function (loaded) {
        loaded[0].forEach(function (entry) {
          var words = loaded[1][entry.url];
          if (!words) return;
          entry.headings = fold(words.headings || '');
          entry.rest += ' ' + fold(words.text || '');
        });
        document.dispatchEvent(new Event('cm-search-words'));
      }).catch(function () { list.words = null; });
    }
    return list.items;
  }
  // One spelling for British and American readers, on both sides of the comparison.
  function fold(text) { return text.toLowerCase().replace(/(col|behavi|fav)our/g, '$1or').replace(/\bgrey/g, 'gray').replace(/centre/g, 'center').replace(/catalogue/g, 'catalog'); }
  var fillers = /^(a|an|and|the|of|to|in|on|for|with|is|do|i|how|or|from|vs|versus|my|can)$/;
  function searchWords(query) {
    var words = fold(query).split(/\s+/);
    var telling = words.filter(function (word) { return !fillers.test(word); });
    return telling.length ? telling : words;
  }
  // A word in the title counts most, and more at its start or when it is the whole title; then headings, then the text.
  // Every word must appear, unless "some" asks for the pages that hold the most of them.
  function searchScore(entry, words, query, some) {
    var score = entry.find === query ? 100 : 0;
    var found = 0;
    for (var i = 0; i < words.length; i++) {
      var at = entry.find.indexOf(words[i]);
      if (at >= 0) found++;
      if (at === 0) score += 30;
      else if (at > 0) score += /[^a-z0-9]/.test(entry.find.charAt(at - 1)) ? 24 : 14;
      else if (entry.headings.indexOf(words[i]) >= 0) { score += 8; found++; }
      else if (entry.rest.indexOf(words[i]) >= 0) { score += 3; found++; }
      else if (!some) return 0;
    }
    if (!found) return 0;
    return score + (some ? found * 100 : 0) - Math.min(entry.find.length, 60) / 60;
  }
  function wireSearch(root, onQuery) {
    var input = root.querySelector('input');
    var results = root.querySelector('[data-cm-search-results]');
    var status = root.querySelector('[role="status"]');
    var run = 0;
    // The query the results on screen belong to.
    var shownFor = '';
    // Counts what a waiting Enter belongs to, so a later one, or closing the dialog, cancels it.
    var going = 0;
    function current() { return input.value.trim().toLowerCase(); }
    function links() { return Array.prototype.slice.call(results.querySelectorAll('a')); }
    function show() {
      var query = current();
      var mine = ++run;
      if (onQuery) onQuery(input.value.trim());
      if (query.length < 2) { results.textContent = ''; status.textContent = query ? 'Type at least two letters.' : ''; shownFor = query; return Promise.resolve(); }
      var words = searchWords(query);
      status.textContent = 'Searching';
      return Promise.all(searchLists.map(function (list) {
        return searchList(list).then(function (items) {
          return function (some) {
            return items.map(function (entry) { return { entry: entry, score: searchScore(entry, words, fold(query), some) }; })
              .filter(function (hit) { return hit.score > 0; }).sort(function (a, b) { return b.score - a.score; });
          };
        }, function () { return null; });
      })).then(function (searches) {
        if (mine !== run) return;
        var search = function (some) { return searches.map(function (list) { return list && list(some); }); };
        var found = search(false);
        var closest = words.length > 1 && !found.some(function (hits) { return hits && hits.length; });
        if (closest) found = search(true);
        var total = 0;
        var shown = 0;
        results.textContent = '';
        shownFor = query;
        found.forEach(function (hits, i) {
          if (!hits || !hits.length) return;
          total += hits.length;
          shown += Math.min(hits.length, searchLists[i].limit);
          var group = document.createElement('section');
          var heading = document.createElement('h2');
          var list = document.createElement('ul');
          heading.textContent = searchLists[i].title;
          hits.slice(0, searchLists[i].limit).forEach(function (hit) {
            var item = document.createElement('li');
            var link = document.createElement('a');
            var title = document.createElement('strong');
            var text = document.createElement('span');
            link.href = hit.entry.url;
            title.textContent = hit.entry.title;
            text.textContent = hit.entry.text;
            link.append(title, text);
            item.append(link);
            list.append(item);
          });
          group.append(heading, list);
          results.append(group);
        });
        var failed = found.filter(function (hits) { return !hits; }).length;
        status.textContent = (closest && total ? 'Nothing has all of these words. The closest ' + (shown === 1 ? 'result' : shown + ' results') : total > shown ? 'The best ' + shown + ' of ' + total + ' results' : total ? total + (total === 1 ? ' result' : ' results') : 'Nothing matches "' + input.value.trim() + '". Try fewer or shorter words.')
          + (failed ? ' Part of the search could not load. Type again to retry.' : '');
      });
    }
    var timer = 0;
    input.addEventListener('input', function () { clearTimeout(timer); timer = setTimeout(show, 90); });
    // Not while the reader is on one of the results, which drawing them again would take away.
    document.addEventListener('cm-search-words', function () { if (shownFor.length > 1 && shownFor === current() && !results.contains(document.activeElement)) show(); });
    root.addEventListener('submit', function (event) {
      event.preventDefault();
      var wanted = current();
      var mine = ++going;
      var open = function () { var first = links()[0]; if (first && mine === going && shownFor === wanted && current() === wanted) first.click(); };
      // Enter pressed before the new results are drawn waits for them instead of opening one of the previous query.
      if (shownFor === wanted) { open(); return; }
      clearTimeout(timer);
      show().then(open);
    });
    root.addEventListener('keydown', function (event) {
      if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
      var all = links();
      if (!all.length) return;
      event.preventDefault();
      var at = all.indexOf(document.activeElement) + (event.key === 'ArrowDown' ? 1 : -1);
      if (at < 0) input.focus(); else all[Math.min(at, all.length - 1)].focus();
    });
    return { input: input, show: show, cancel: function () { going++; } };
  }
  var searchPage = document.querySelector('[data-cm-search-page]');
  if (searchPage) {
    searchPage.hidden = false;
    var pageSearch = wireSearch(searchPage, function (query) {
      if (history.replaceState) history.replaceState(null, '', query ? '?q=' + encodeURIComponent(query) : location.pathname);
    });
    pageSearch.input.value = new URLSearchParams(location.search).get('q') || '';
    pageSearch.input.focus();
    if (pageSearch.input.value) pageSearch.show();
  }
  var searchDialog = null;
  function openSearch() {
    if (searchPage) { searchPage.querySelector('input').focus(); return; }
    if (!searchDialog) {
      var dialog = document.createElement('dialog');
      dialog.className = 'cm-search';
      dialog.setAttribute('aria-label', 'Search');
      dialog.innerHTML = '<form class="cm-searchbox" role="search"><div class="cm-searchbox__bar"><input type="search" aria-label="Search the site" placeholder="Search docs, commands and types" autocomplete="off" spellcheck="false" />'
        + '<button type="button">Close</button></div><p role="status"></p><div class="cm-searchbox__results" data-cm-search-results></div></form>';
      document.body.append(dialog);
      dialog.querySelector('button').addEventListener('click', function () { dialog.close(); });
      // A press on the backdrop lands on the dialog itself; the form covers the rest of it.
      dialog.addEventListener('mousedown', function (event) { if (event.target === dialog) dialog.close(); });
      searchDialog = { dialog: dialog, search: wireSearch(dialog.querySelector('form')) };
      dialog.addEventListener('close', searchDialog.search.cancel);
    }
    if (!searchDialog.dialog.open) searchDialog.dialog.showModal();
    searchDialog.search.input.select();
    searchLists.forEach(function (list) { searchList(list).catch(function () { }); });
  }
  document.addEventListener('click', function (event) {
    var opener = event.target.closest && event.target.closest('[data-cm-search-open]');
    if (!opener || event.defaultPrevented || event.button || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || !window.HTMLDialogElement) return;
    event.preventDefault();
    openSearch();
  });
  document.addEventListener('keydown', function (event) {
    var typing = event.target.closest && event.target.closest('input, textarea, select, [contenteditable], .cm-replay');
    var slash = event.key === '/' && !typing && !event.ctrlKey && !event.metaKey && !event.altKey;
    var quick = (event.key === 'k' || event.key === 'K') && (event.ctrlKey || event.metaKey) && !event.shiftKey && !event.altKey;
    if ((!slash && !quick) || event.defaultPrevented || !window.HTMLDialogElement) return;
    event.preventDefault();
    openSearch();
  });
})();
