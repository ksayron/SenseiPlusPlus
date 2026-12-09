import * as vscode from 'vscode';
import { randomBytes } from 'node:crypto';
import type { CodeUnderstanding } from './extension';

interface Session { id: string; title: string; revision: number; completedAt: string | null; receipt: { path: string } | null }

export async function configureAi(app: CodeUnderstanding) {
  await vscode.window.showInformationMessage('Используется Codex CLI с текущим входом и настройками Codex. Отдельный ключ не нужен.');
}

export async function openQuiz(app: CodeUnderstanding) {
  await app.refresh();
  const roots = app.state.workspaceRoots;
  if (!roots.length) throw new Error('open_a_local_git_project_first');
  const root = roots.length === 1 ? roots[0] : (await vscode.window.showQuickPick(roots, { title: 'Проект для проверки staged-кода' }));
  if (!root) return;
  const panel = vscode.window.createWebviewPanel('sensei.quiz', 'Sensei++ · Проверка кода', vscode.ViewColumn.Active,
    { enableScripts: true, localResourceRoots: [vscode.Uri.joinPath(app.context.extensionUri, 'media')], retainContextWhenHidden: true });
  let session: Session | undefined;
  let fingerprint: string | undefined;
  let chain = Promise.resolve();
  let disposed = false;
  const send = (value: unknown) => { if (!disposed) void panel.webview.postMessage(value); };
  const load = async () => {
    const settings = await app.call('quiz.settings');
    const sessions = await app.call<Session[]>('quiz.list', { root });
    send({ type: 'home', settings, sessions, profile: app.state.profile });
  };
  panel.onDidDispose(() => { disposed = true; });
  panel.webview.onDidReceiveMessage(message => {
    if (!message || typeof message.type !== 'string' || !['ready', 'configure', 'test', 'login', 'preview', 'generate', 'open', 'answers', 'grade', 'reassess', 'sync', 'web', 'home'].includes(message.type)) return;
    chain = chain.then(async () => {
      if (disposed) return;
      const type = message.type;
      if (!['answers', 'ready'].includes(type)) send({ type: 'busy', text: type === 'grade' ? 'ИИ проверяет ответы… Это может занять до двух минут.' : type === 'generate' ? 'Составляем вопросы по staged-коду…' : 'Выполняем действие…' });
      switch (type) {
        case 'ready': case 'home': session = undefined; await load(); break;
        case 'configure': await configureAi(app); await load(); break;
        case 'test': {
          const result = await app.cancellable<{ model: string }>('Проверка Codex CLI', 'quiz.test'); send({ type: 'notice', text: `Соединение работает · ${result.model}` }); break;
        }
        case 'login': await app.login('Personal'); await load(); break;
        case 'preview': {
          const preview = await app.call<{ fingerprint: string }>('quiz.preview', { root }); fingerprint = preview.fingerprint; send({ type: 'preview', preview }); break;
        }
        case 'generate': {
          if (!fingerprint) throw new Error('preview_stage_first');
          session = await app.cancellable<Session>('Вопросы по staged-коду', 'quiz.generate', { root, fingerprint }); send({ type: 'session', session }); break;
        }
        case 'open': {
          if (typeof message.id !== 'string' || !/^[a-f\d-]{36}$/i.test(message.id)) throw new Error('invalid_check');
          session = await app.call<Session>('quiz.get', { id: message.id }); send({ type: 'session', session }); break;
        }
        case 'answers': case 'grade': {
          if (!session || session.completedAt) throw new Error('open_an_unfinished_check');
          if (!message.answers || typeof message.answers !== 'object' || Array.isArray(message.answers)) throw new Error('invalid_answers');
          session = await app.call<Session>('quiz.answers', { id: session.id, revision: session.revision, answers: message.answers, assisted: message.assisted === true });
          send({ type: 'saved' });
          if (type === 'grade') { session = await app.cancellable<Session>('Оценка понимания кода', 'quiz.grade', { id: session.id }); send({ type: 'session', session }); }
          break;
        }
        case 'sync': {
          if (!session) throw new Error('open_a_check');
          session = await app.cancellable<Session>('Сохранение результата на Sensei++', 'quiz.sync', { id: session.id }); send({ type: 'session', session }); break;
        }
        case 'reassess': {
          if (!session?.completedAt) throw new Error('complete_code_check_first');
          session = await app.cancellable<Session>('Повторная оценка сохранённых ответов', 'quiz.reassess', { id: session.id }); send({ type: 'session', session }); break;
        }
        case 'web': {
          if (!session?.receipt || !app.state.profile.issuer) throw new Error('sync_the_check_first');
          const destination = new URL(session.receipt.path, app.state.profile.issuer);
          if (destination.origin !== new URL(app.state.profile.issuer).origin || !destination.pathname.startsWith('/learn/code-checks')) throw new Error('invalid_destination');
          await vscode.env.openExternal(vscode.Uri.parse(destination.toString())); break;
        }
      }
      send({ type: 'idle' });
    }).catch(error => { send({ type: 'error', text: explain(error instanceof Error ? error.message : 'agent_operation_failed') }); });
  });
  const nonce = randomBytes(20).toString('hex');
  const css = panel.webview.asWebviewUri(vscode.Uri.joinPath(app.context.extensionUri, 'media', 'quiz.css'));
  const script = panel.webview.asWebviewUri(vscode.Uri.joinPath(app.context.extensionUri, 'media', 'quiz.js'));
  panel.webview.html = `<!doctype html><html lang="ru"><head><meta charset="UTF-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src ${panel.webview.cspSource}; script-src 'nonce-${nonce}';"><link rel="stylesheet" href="${css}"><title>Проверка понимания кода</title></head><body>
    <main><header><h1>Понимаешь ли ты новую фичу?</h1><p>Проверь решения в staged-коде и выбери, что изучить дальше.</p></header>
    <div class="toolbar"><button id="home" type="button">Мои проверки</button><button id="configure" type="button">О Codex CLI</button><button id="test" type="button">Проверить соединение</button><button id="login" type="button">Войти в Sensei++</button></div>
    <p id="account"></p><p id="status" role="status" aria-live="polite">Загружаем локальные проверки…</p><p id="error" role="alert"></p>
    <section id="home-view"><button id="preview" class="primary" type="button">Проверить текущий Git stage</button><div id="stage" hidden><h2>Код для проверки</h2><p id="files"></p><details><summary>Посмотреть отправляемый staged diff</summary><pre id="source"></pre></details><p>Код будет отправлен через Codex CLI по нажатию кнопки и использует доступный лимит Codex. Вопросы и ответы сохраняются локально с защитой Windows.</p><button id="generate" class="primary" type="button">Отправить код и составить вопросы</button></div><h2>Сохранённые проверки</h2><div id="sessions"></div></section>
    <section id="check-view" hidden><h2 id="check-title"></h2><p id="model"></p><form id="answers"><div id="questions"></div><label id="assisted-label" class="choice"><input id="assisted" type="checkbox">При ответах использовал подсказки или ИИ</label><p id="saved" role="status"></p><button id="grade" class="primary" type="submit">Завершить и получить результат</button></form><div id="result-actions" hidden><p>ИИ-проверка кода учитывается в общем показателе знаний после синхронизации. Источник оценки будет виден на сайте.</p><button id="sync" class="primary" type="button">Синхронизировать результат</button><button id="web" type="button" hidden>Открыть результат на сайте</button><details><summary>Перепроверить оценку</summary><p>Выбранная в настройках модель заново оценит те же сохранённые ответы. История останется; после синхронизации новая оценка заменит прежний вклад без дополнительного веса.</p><button id="reassess" type="button">Перепроверить сохранённые ответы</button></details></div></section>
    </main><script nonce="${nonce}" src="${script}"></script></body></html>`;
}

function explain(code: string) {
  const messages: Record<string, string> = {
    agent_timeout: 'Локальный агент не ответил вовремя. Попробуйте обновить состояние.',
    agent_cancelled: 'Ожидание ответа отменено.',
    agent_timeout_outcome_unknown: 'Агент не подтвердил результат вовремя. Команда могла завершиться. Проверьте состояние сессии перед повторной отправкой.',
    agent_cancelled_outcome_unknown: 'Ожидание отменено, но команда могла завершиться. Проверьте состояние сессии перед повторной отправкой.',
    codex_cli_not_found: 'Codex CLI не найден. Установи Codex и проверь доступность команды codex.',
    codex_cli_failed: 'Codex CLI не выполнил запрос. Проверь вход в Codex и доступный лимит; ответы сохранены.',
    codex_invalid_response: 'Codex вернул некорректный ответ. Попробуй снова; ответы сохранены.',
    stage_is_empty: 'Git stage пуст. Добавь новую фичу в stage и повтори.',
    configure_openrouter_first: 'Сначала настрой модель и API-ключ OpenRouter.',
    sign_in_required: 'Войди в Sensei++, чтобы сопоставить вопросы с концептами и сохранить результат в свой аккаунт.',
    service_connection_failed: 'Не удалось подключиться к сервису. Проверь, что Sensei++ запущен по адресу из подключения, включая https, и доступен сервис ИИ. Сохранённые проверки не изменены; повтори попытку.',
    sensei_connection_failed: 'Не удалось подключиться к Sensei++ для обновления входа. Проверь адрес сервера, включая https. Для локального запуска выполни scripts/Start-CodeDemo.ps1 из проекта Sensei++. Сохранённые проверки не изменены.',
    openrouter_rate_limited_retry_later: 'Лимит OpenRouter. Ответы сохранены; повтори позже или выбери другую бесплатную модель.',
    openrouter_key_rejected: 'OpenRouter отклонил ключ. Проверь его в настройках.',
    openrouter_invalid_response_retry: 'Модель вернула некорректный ответ. Ответы сохранены; повтори оценку или выбери другую бесплатную модель.',
    openrouter_answer_truncated_choose_another_model: 'Ответ модели не поместился в лимит. Ответы сохранены; выбери другую бесплатную модель и повтори.',
    openrouter_empty_answer_choose_another_model: 'Модель не вернула итоговый ответ. Выбери другую бесплатную модель; введённые ответы сохранены.',
    no_published_learning_concepts: 'В каталоге пока нет доступных опубликованных заданий. Открой библиотеку Sensei++ и проверь содержимое.',
    code_check_sign_in_again_required: 'Нужно обновить разрешения: войди в Sensei++ повторно, затем синхронизируй сохранённый результат.',
    stage_changed_preview_again: 'Stage изменился. Посмотри актуальный код и запусти проверку снова.',
    quiz_not_grounded_in_stage: 'Модель не связала вопросы с кодом. Сохранённые проверки не изменены; повтори попытку.',
    answer_every_question_first: 'Ответь на все вопросы перед оценкой.',
    cancelled: 'Действие отменено. Сохранённые ответы доступны в «Мои проверки».',
    code_check_revision_changed: 'Проверка изменилась в другом окне. Открой её заново в «Мои проверки».',
    assessment_quote_not_in_answer: 'Старая версия агента отклонила неточную цитату модели. Ответы сохранены; обнови расширение и перезагрузи окно VS Code.',
    code_check_replacement_changed: 'Эту оценку уже заменили. Открой актуальную проверку в «Мои проверки».',
  };
  return messages[code] ?? `Не удалось завершить действие (${code}). Сохранённые ответы доступны в «Мои проверки».`;
}
