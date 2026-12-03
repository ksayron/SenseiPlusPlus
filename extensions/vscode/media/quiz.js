(() => {
  const vscode = acquireVsCodeApi();
  const $ = id => document.getElementById(id);
  let current, timer, busy = false;
  const send = (type, extra = {}) => vscode.postMessage({ type, ...extra });
  const text = (tag, value, className) => { const node = document.createElement(tag); node.textContent = value; if (className) node.className = className; return node; };
  const answers = () => Object.fromEntries([...document.querySelectorAll('textarea[data-question]')].map(el => [el.dataset.question, el.value]));
  function save() { clearTimeout(timer); if (current && !current.completedAt) send('answers', { answers: answers(), assisted: $('assisted').checked }); }
  function activity(value) { busy = value; document.querySelectorAll('button, textarea, input[type=checkbox]').forEach(b => { b.disabled = value; }); $('answers').setAttribute('aria-busy', String(value)); }
  for (const id of ['home', 'configure', 'test', 'login', 'preview', 'generate', 'sync', 'web', 'reassess']) $(id).addEventListener('click', () => { clearTimeout(timer); if (!busy) send(id); });
  $('answers').addEventListener('submit', event => { event.preventDefault(); clearTimeout(timer); if (!busy) send('grade', { answers: answers(), assisted: $('assisted').checked }); });
  $('assisted').addEventListener('change', save);
  window.addEventListener('message', ({ data }) => {
    if (!data || !data.type) return;
    if (data.type === 'busy') { $('error').textContent = ''; $('status').textContent = data.text; activity(true); return; }
    if (data.type === 'idle') { const wasBusy = busy; activity(false); if (wasBusy) $('status').textContent = ''; return; }
    if (data.type === 'error') { activity(false); $('error').textContent = data.text; $('status').textContent = ''; return; }
    if (data.type === 'notice') { $('status').textContent = data.text; activity(false); return; }
    if (data.type === 'saved') { $('saved').textContent = 'Ответы сохранены локально'; return; }
    if (data.type === 'home') {
      $('status').textContent = '';
      current = undefined; $('check-view').hidden = true; $('home-view').hidden = false; $('stage').hidden = true;
      $('account').textContent = `${data.profile.signedIn ? 'Аккаунт: ' + data.profile.displayName : 'Вход в Sensei++ не выполнен'} · ${data.settings.model} · используется вход Codex`;
      $('login').textContent = data.profile.signedIn ? 'Обновить вход' : 'Войти в Sensei++';
      $('sessions').replaceChildren();
      if (!data.sessions.length) $('sessions').append(text('p', 'Пока нет проверок. Подготовь новую фичу и добавь её в Git stage.'));
      for (const s of data.sessions) {
        const row = text('div', '', 'session-row'); const button = text('button', s.title); button.type = 'button'; button.addEventListener('click', () => send('open', { id: s.id }));
        row.append(button, text('span', `${s.completedAt ? s.receipt ? 'На сайте' : 'Результат готов' : 'Можно продолжить'} · ${new Date(s.createdAt).toLocaleString()}`)); $('sessions').append(row);
      }
    }
    if (data.type === 'preview') {
      $('stage').hidden = false; $('files').textContent = data.preview.files.join(' · '); $('source').textContent = data.preview.sourceText; $('stage').scrollIntoView({ block: 'start' });
    }
    if (data.type === 'session') {
      clearTimeout(timer); current = data.session; $('home-view').hidden = true; $('check-view').hidden = false;
      $('check-title').textContent = current.title; $('model').textContent = `${current.model} · ${current.completedAt ? 'Проверка завершена' : 'Ответь своими словами'}`;
      $('questions').replaceChildren();
      current.questions.forEach((q, index) => {
        const section = text('section', '', 'question'); section.append(text('h3', `${index + 1}. ${q.prompt}`), text('pre', q.codeReference));
        if (!current.completedAt) {
          const label = text('label', 'Твой ответ'); const input = document.createElement('textarea'); input.dataset.question = q.id; input.value = q.answer; input.maxLength = 6000; input.rows = 5; input.required = true;
          input.addEventListener('input', () => { $('saved').textContent = 'Есть несохранённые изменения…'; clearTimeout(timer); timer = setTimeout(save, 650); }); label.append(input); section.append(label);
        } else {
          section.append(text('h4', 'Твой ответ'), text('p', q.answer), text('h4', q.score === null ? 'Недостаточно контекста для оценки' : `Результат: ${Math.round(q.score * 100)}%`), text('p', q.feedback));
          const details = document.createElement('details'); details.append(text('summary', 'Критерии оценки'), text('p', q.rubric)); section.append(details);
        }
        $('questions').append(section);
      });
      $('assisted').checked = current.assisted; $('assisted-label').hidden = !!current.completedAt; $('grade').hidden = !!current.completedAt;
      $('saved').textContent = current.completedAt ? 'Результат сохранён локально' : 'Ответы сохраняются локально';
      $('result-actions').hidden = !current.completedAt; $('sync').hidden = !!current.receipt; $('web').hidden = !current.receipt;
      if (current.receipt) $('saved').textContent = 'Результат синхронизирован с Sensei++';
      $('check-title').tabIndex = -1; $('check-title').focus();
    }
  });
  send('ready');
})();
