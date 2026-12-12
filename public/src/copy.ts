const en = {
  "skip": "Skip to content",
  "overview": "Product",
  "workflow": "How it works",
  "faq": "FAQ",
  "open": "Open Sensei++",
  "brand": "Sensei++",
  "kicker": "DEVELOPER WORKSPACE",
  "title": "Code reviews and\ndeveloper learning",
  "intro": "Review staged changes with GitLab issue context. Answer questions about the implementation and share a summary with your team.",
  "see": "Explore an example",
  "personal": "Open Personal",
  "work": "Open Work",
  "sample": "INTERACTIVE EXAMPLE",
  "repo": "stocklab / backend",
  "sampleIssue": "Add symbols to a watchlist",
  "status": "Ready to review",
  "change": "Staged change",
  "issue": "GitLab issue #4",
  "finding": "Handle duplicate additions",
  "findingDetail": "A repeated request should return the existing watchlist entry rather than create a second one.",
  "question": "How does the API prevent duplicate entries when two requests arrive together?",
  "answer": "A unique constraint enforces one entry per user and symbol. The API returns the existing entry if an insert conflicts.",
  "report": "Watchlist additions",
  "reportBody": "The review covers duplicate requests and how the API handles a concurrent insert. A lead can open the report from the project.",
  "badge": "Example data",
  "exampleComment": "// Ignore duplicate watchlist additions",
  "stages": [
    "Review",
    "Questions",
    "Report"
  ],
  "stageCaptions": [
    "Staged changes + selected issue",
    "Code-understanding check",
    "Project review summary"
  ],
  "workLabel": "01 / WORK",
  "workTitle": "Project reviews",
  "workIntro": "Review against the issue, not just the diff.",
  "local": "Local agent",
  "localText": "Start with staged files and choose which context to include before sending it to the configured model.",
  "gitlab": "GitLab issues",
  "gitlabText": "Find issues for the linked repository and choose the one that explains the change.",
  "reporting": "Reports for leads",
  "reportingText": "Open submitted summaries in the project. What each person can see depends on their role.",
  "personalLabel": "02 / PERSONAL",
  "personalTitle": "Technical learning",
  "personalText": "Read technical materials, try short worked examples, and practise with a Personal account. Your private history is separate from Work.",
  "topics": [
    "C# / .NET",
    "PostgreSQL",
    "RabbitMQ",
    "HTTP"
  ],
  "faqTitle": "Frequently asked questions",
  "questions": [
    [
      "Does the landing page need an account?",
      "No. The example on this page is interactive, uses sample data, and makes no model or GitLab requests. Sign in to use Work or Personal."
    ],
    [
      "Does code leave my device?",
      "The agent reads staged changes locally. When you run an AI review, the approved context goes to the configured model. The full review source stays in local history; submitted Work reports are shared according to project access."
    ],
    [
      "Can I use Personal without a company?",
      "Yes. Personal has its own account and learning history. A Work account belongs to one organization and is provisioned separately."
    ],
    [
      "Does Sensei++ replace human review?",
      "No. It provides feedback and questions about the change. It does not merge code, certify knowledge, or replace your team’s review."
    ]
  ],
  "bottomTitle": "Open your workspace",
  "bottomText": "Choose Work for projects and team reports, or Personal for learning.",
  "footer": "Reviews and technical learning",
  "lang": "Language",
  "demoAria": "Example stages"
}
const ru: typeof en = {
  "skip": "К содержимому",
  "overview": "Возможности",
  "workflow": "Как это работает",
  "faq": "Вопросы",
  "open": "Открыть Sensei++",
  "brand": "Sensei++",
  "kicker": "СРЕДА РАЗРАБОТЧИКА",
  "title": "Проверка кода и\nобучение разработчиков",
  "intro": "Проверяйте подготовленные изменения с учётом задачи GitLab. Отвечайте на вопросы о реализации и делитесь отчётом с командой.",
  "see": "Открыть пример",
  "personal": "Открыть личный раздел",
  "work": "Открыть рабочий раздел",
  "sample": "ИНТЕРАКТИВНЫЙ ПРИМЕР",
  "repo": "stocklab / backend",
  "sampleIssue": "Добавить инструменты в список наблюдения",
  "status": "Готово к проверке",
  "change": "Подготовленное изменение",
  "issue": "Задача GitLab №4",
  "finding": "Обработка повторного добавления",
  "findingDetail": "Повторный запрос должен возвращать существующую запись, а не создавать вторую.",
  "question": "Как API предотвращает дублирование записей, если два запроса приходят одновременно?",
  "answer": "Ограничение уникальности допускает одну запись для каждой пары «пользователь и инструмент». При конфликте вставки API возвращает существующую запись.",
  "report": "Добавление в список наблюдения",
  "reportBody": "Проверка охватывает повторные запросы и обработку одновременной вставки. Руководитель проекта может открыть отчёт в рабочем разделе.",
  "badge": "Данные примера",
  "exampleComment": "// Не добавляем повторную запись",
  "stages": [
    "Проверка",
    "Вопросы",
    "Отчёт"
  ],
  "stageCaptions": [
    "Изменения и выбранная задача",
    "Проверка понимания кода",
    "Отчёт в проекте"
  ],
  "workLabel": "01 / РАБОЧИЙ РАЗДЕЛ",
  "workTitle": "Проверки в проектах",
  "workIntro": "Проверка изменений с учётом требований задачи.",
  "local": "Локальный агент",
  "localText": "Агент читает подготовленные изменения. Перед отправкой в настроенную модель можно выбрать, какие данные включить.",
  "gitlab": "Задачи GitLab",
  "gitlabText": "Выберите задачу связанного репозитория, чтобы добавить требования к проверке.",
  "reporting": "Отчёты для руководителей",
  "reportingText": "Отправленные отчёты доступны в проекте. Состав данных зависит от роли участника.",
  "personalLabel": "02 / ЛИЧНЫЙ РАЗДЕЛ",
  "personalTitle": "Технические материалы и практика",
  "personalText": "В личной учётной записи доступны материалы, короткие разборы и практика. История обучения хранится отдельно от рабочей учётной записи.",
  "topics": [
    "C# / .NET",
    "PostgreSQL",
    "RabbitMQ",
    "HTTP"
  ],
  "faqTitle": "Частые вопросы",
  "questions": [
    [
      "Нужна ли учётная запись для просмотра сайта?",
      "Нет. Интерактивный пример использует демонстрационные данные и не обращается к модели или GitLab. Для рабочих проектов и обучения нужен вход."
    ],
    [
      "Покидает ли код устройство?",
      "Агент читает подготовленные изменения на устройстве. При проверке с ИИ одобренные данные передаются настроенной модели. Полный исходный код проверки остаётся в локальной истории. Отправленные отчёты доступны согласно правам в проекте."
    ],
    [
      "Можно ли учиться без рабочей учётной записи?",
      "Да. Для обучения предусмотрена отдельная личная учётная запись со своей историей. Рабочая учётная запись относится к одной организации и создаётся отдельно."
    ],
    [
      "Заменяет ли Sensei++ проверку кода командой?",
      "Нет. Sensei++ даёт обратную связь и задаёт вопросы об изменении, но не выполняет слияние кода, не подтверждает квалификацию и не заменяет проверку командой."
    ]
  ],
  "bottomTitle": "Открыть раздел Sensei++",
  "bottomText": "Рабочий раздел содержит проекты и отчёты, личный — материалы и практику.",
  "footer": "Проверка кода и обучение",
  "lang": "Язык",
  "demoAria": "Этапы примера"
}
export const copy = { en, ru }
export type Language = keyof typeof copy
export type Copy = typeof en
