(() => {
  const schemeMeta = document.querySelector('meta[name="color-scheme"]');
  const storageKey = 'memorial-color-scheme';

  const systemDark = matchMedia('(prefers-color-scheme: dark)');

  function updateAutoLabels() {
    const resolved = systemDark.matches ? 'IDE' : 'свет';
    document.querySelectorAll('[data-theme-choice="light dark"]').forEach((button) => {
      button.textContent = `Авто: ${resolved}`;
    });
  }

  function updateThemeButtons() {
    const current = schemeMeta?.content || 'light dark';
    document.querySelectorAll('[data-theme-choice]').forEach((button) => {
      button.setAttribute('aria-pressed', String(button.dataset.themeChoice === current));
    });
    updateAutoLabels();
  }

  systemDark.addEventListener('change', updateAutoLabels);

  function setTheme(value, persist = true) {
    if (!schemeMeta) return;
    schemeMeta.content = value;
    if (persist) {
      try {
        if (value === 'light dark') localStorage.removeItem(storageKey);
        else localStorage.setItem(storageKey, value);
      } catch {}
    }
    updateThemeButtons();
  }

  document.querySelectorAll('[data-theme-choice]').forEach((button) => {
    button.addEventListener('click', () => setTheme(button.dataset.themeChoice));
  });
  window.addEventListener('storage', (event) => {
    if (event.key === storageKey) setTheme(event.newValue || 'light dark', false);
  });
  updateThemeButtons();

  function toast(message) {
    let region = document.querySelector('[data-toast]');
    if (!region) {
      region = document.createElement('div');
      region.className = 'toast';
      region.dataset.toast = '';
      region.setAttribute('role', 'status');
      region.setAttribute('aria-live', 'polite');
      document.body.append(region);
    }
    region.textContent = message;
    clearTimeout(toast.timer);
    toast.timer = setTimeout(() => { region.textContent = ''; }, 5000);
  }

  document.querySelectorAll('[data-demo-action]').forEach((button) => {
    button.addEventListener('click', () => toast(button.dataset.demoAction));
  });

  async function copyText(text) {
    if (navigator.clipboard?.writeText) {
      let timeout;
      try {
        await Promise.race([
          navigator.clipboard.writeText(text),
          new Promise((_, reject) => { timeout = setTimeout(reject, 1500); })
        ]);
        return;
      } catch {
      } finally {
        clearTimeout(timeout);
      }
    }
    const previousFocus = document.activeElement;
    const field = document.createElement('textarea');
    field.value = text;
    field.readOnly = true;
    field.style.cssText = 'position:fixed;inset-block-start:0;opacity:0';
    document.body.append(field);
    field.select();
    try {
      if (!document.execCommand('copy')) throw new Error('Copy failed');
    } finally {
      field.remove();
      previousFocus?.focus({ preventScroll: true });
    }
  }

  document.querySelectorAll('[data-copy-target]').forEach((button) => {
    button.addEventListener('click', async () => {
      const target = document.getElementById(button.dataset.copyTarget);
      const status = document.querySelector(`[data-copy-status="${button.id}"]`);
      try {
        await copyText(target?.innerText.trim() || '');
        if (status) status.textContent = 'Цитата и источник скопированы.';
        toast('Цитата и источник скопированы.');
      } catch {
        if (status) status.textContent = 'Не удалось скопировать. Разрешите доступ к буферу обмена.';
      }
    });
  });

  const moratoriumForm = document.querySelector('[data-moratorium-form]');
  moratoriumForm?.addEventListener('submit', (event) => {
    event.preventDefault();
    const data = new FormData(moratoriumForm);
    const durationSelect = moratoriumForm.querySelector('[name="duration"]');
    const duration = durationSelect.options[durationSelect.selectedIndex].text;
    const targetSelect = moratoriumForm.querySelector('[name="target"]');
    const target = targetSelect.options[targetSelect.selectedIndex].text;
    toast(`Демо: мораторий «${duration}» применён к объекту «${target}».`);
    const result = document.querySelector('[data-moratorium-result]');
    if (result) result.textContent = `Мораторий применён: ${target}. Срок: ${duration}. Причина: ${data.get('reason')}`;
  });

  const deletePreview = document.getElementById('delete-preview');
  const deleteConfirm = document.getElementById('delete-confirm');
  const deleteInput = document.getElementById('delete-title-input');
  const finalDeleteButton = document.getElementById('final-delete-button');
  let deletion = null;

  document.querySelectorAll('[data-hard-delete]').forEach((button) => {
    button.addEventListener('click', () => {
      deletion = { title: button.dataset.title, kind: button.dataset.kind, scope: button.dataset.scope };
      document.getElementById('delete-preview-title').textContent = `Удалить ${deletion.kind}?`;
      document.getElementById('delete-object-name').textContent = deletion.title;
      document.getElementById('delete-object-scope').textContent = deletion.scope;
      deletePreview.showModal();
    });
  });

  deletePreview?.addEventListener('close', () => {
    if (deletePreview.returnValue === 'continue' && deletion) {
      document.getElementById('delete-confirm-title').textContent = `Подтверждение: ${deletion.title}`;
      document.getElementById('delete-confirm-instruction').textContent = `Введите точное название «${deletion.title}». Это действие необратимо.`;
      deleteInput.value = '';
      deleteInput.dataset.expected = deletion.title;
      finalDeleteButton.disabled = true;
      deleteConfirm.showModal();
    }
    deletePreview.returnValue = '';
  });

  deleteInput?.addEventListener('input', () => {
    finalDeleteButton.disabled = deleteInput.value !== deleteInput.dataset.expected;
  });

  deleteConfirm?.addEventListener('close', () => {
    if (deleteConfirm.returnValue === 'delete' && deleteInput.value === deleteInput.dataset.expected) {
      toast(`Демо: «${deletion.title}» удалено. Реальные данные не изменены.`);
    }
    deleteConfirm.returnValue = '';
  });

  const reader = document.querySelector('[data-reader]');
  if (reader) {
    const disclosure = reader.querySelector('.reader-disclosure');
    const compactReader = matchMedia('(max-width: 900px)');
    const syncReaderDisclosure = (query) => { if (disclosure) disclosure.open = !query.matches; };
    syncReaderDisclosure(compactReader);
    compactReader.addEventListener('change', syncReaderDisclosure);

    const protectedArea = reader.querySelector('.protected-copy');
    ['contextmenu', 'selectstart', 'dragstart'].forEach((eventName) => {
      protectedArea?.addEventListener(eventName, (event) => event.preventDefault());
    });
    protectedArea?.addEventListener('copy', (event) => event.preventDefault());

    const positionKey = 'memorial-demo-reading-position';
    const status = document.querySelector('[data-position-status]');
    const blocks = [...reader.querySelectorAll('[data-reading-block]')];
    let saveTimer;
    let ticking = false;

    function currentPosition() {
      const topLine = (document.querySelector('.site-header')?.getBoundingClientRect().height || 0) + 32;
      const block = blocks.find((item) => item.getBoundingClientRect().bottom > topLine) || blocks.at(-1);
      if (!block) return null;
      const rect = block.getBoundingClientRect();
      return {
        workVersionId: 'demo-version-1',
        workPartId: 'demo-chapter-3',
        blockId: block.dataset.readingBlock,
        blockScrollRatio: Math.max(0, Math.min(1, (topLine - rect.top) / Math.max(rect.height, 1))),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight,
        readerSettings: `${getComputedStyle(reader).getPropertyValue('--reading-size') || 'default'}`,
        updatedAt: new Date().toISOString()
      };
    }

    function savePosition() {
      const position = currentPosition();
      if (!position) return;
      try { localStorage.setItem(positionKey, JSON.stringify(position)); } catch {}
      if (status) status.textContent = `Сохранено: ${position.blockId}, ${(position.blockScrollRatio * 100).toFixed(0)}% блока · ${position.viewportWidth}×${position.viewportHeight}`;
    }

    function scheduleSave() {
      clearTimeout(saveTimer);
      saveTimer = setTimeout(savePosition, 650);
    }

    window.addEventListener('scroll', () => {
      if (!ticking) {
        requestAnimationFrame(() => {
          const position = currentPosition();
          if (position && status) status.textContent = `Текущая позиция: ${position.blockId} · ${position.viewportWidth}×${position.viewportHeight}`;
          ticking = false;
        });
        ticking = true;
      }
      scheduleSave();
    }, { passive: true });
    window.addEventListener('pagehide', savePosition);

    async function restorePosition() {
      let position;
      try { position = JSON.parse(localStorage.getItem(positionKey)); } catch {}
      if (!position?.blockId) {
        toast('Сохранённой позиции пока нет. Прокрутите главу и попробуйте снова.');
        return;
      }
      if (document.fonts?.ready) await document.fonts.ready;
      await Promise.all([...document.images].map((image) => image.complete ? Promise.resolve() : image.decode().catch(() => {})));
      const block = reader.querySelector(`[data-reading-block="${CSS.escape(position.blockId)}"]`);
      if (!block) {
        toast('Не удалось найти прежний блок текста.');
        return;
      }
      const topLine = (document.querySelector('.site-header')?.getBoundingClientRect().height || 0) + 32;
      const target = window.scrollY + block.getBoundingClientRect().top + block.getBoundingClientRect().height * position.blockScrollRatio - topLine;
      window.scrollTo({ top: Math.max(0, target), behavior: 'auto' });
      if (status) status.textContent = `Восстановлено: ${position.blockId} · экран ${position.viewportWidth}×${position.viewportHeight}`;
      toast('Демо: позиция восстановлена по блоку и относительному смещению.');
    }

    document.querySelector('[data-restore-position]')?.addEventListener('click', restorePosition);
    document.querySelectorAll('[data-reader-size]').forEach((select) => {
      select.addEventListener('change', () => {
        reader.style.setProperty('--reading-size', select.value);
        scheduleSave();
      });
    });
  }
})();
