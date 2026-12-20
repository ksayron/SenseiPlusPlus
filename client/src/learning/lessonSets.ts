import { additionalBindings, bindings, type LessonBinding } from './lessonIndex'
// Match exact published localization revisions, never a shared topic, title, or translated sibling.
// The catalogue test verifies each GUID against LearningPackDefinition.VersionId("lesson").
export type Language = 'en' | 'ru'
type Text = Record<Language, string>
type Choice = { prompt: Text; options: Text[]; correct: number; why: Text }
type ShortAnswer = { prompt: Text; answer: string; why: Text }
export type Exercise = (Choice | ShortAnswer) & { block?: number }
export type LessonSet = LessonBinding & { questions: Exercise[] }

const text = (en: string, ru: string): Text => ({ en, ru })
export const lessonSets: LessonSet[] = [
  {
    ...bindings.program,
    questions: [
      {
        prompt: text('In the greeting example, change name from "Ada" to "Lin". Type the exact output, without quotes.', 'В примере с приветствием замените значение name с "Ada" на "Lin". Введите строку вывода без кавычек.'),
        answer: 'Hello, Lin!',
        why: text('Interpolation substitutes Lin for {name}. The comma and exclamation mark stay in the string.', 'Вместо {name} подставляется Lin. Запятая и восклицательный знак остаются в строке.'),
      },
      {
        prompt: text('The project builds but prints the wrong name. What did compilation check?', 'Проект собрался, но программа вывела другое имя. Что проверил компилятор?'),
        options: [text('The expected greeting', 'Совпадение с ожидаемым приветствием'), text('Syntax and types', 'Синтаксис и типы'), text('Every possible input', 'Все варианты входных данных')],
        correct: 1,
        why: text('Both "Ada" and "Lin" are valid strings. A test can check which greeting was required.', 'И "Ada", и "Lin" имеют тип string. Совпадение с нужным приветствием проверит тест.'),
      },
      {
        prompt: text('Program.cs is in a console project. Which command builds it if needed and runs it from that directory?', 'Файл Program.cs находится в консольном проекте. Какая команда из каталога проекта при необходимости соберёт и запустит его?'),
        options: [text('dotnet new console', 'dotnet new console'), text('dotnet build', 'dotnet build'), text('dotnet run', 'dotnet run')],
        correct: 2,
        why: text('new creates a project. build compiles it without starting it. run starts the app.', 'new создаёт проект, build собирает без запуска, а run запускает приложение.'),
      },
      {
        prompt: text("What selects the target framework?", "Где задают целевую платформу?"),
        options: [text("The project file", "В файле проекта"), text("The greeting string", "В строке приветствия"), text("The console window", "В окне консоли")],
        correct: 0,
        block: 1,
        why: text("The project file defines the target framework and dependencies.", "Файл проекта задаёт целевую платформу и зависимости."),
      },
      {
        prompt: text("Which part inserts the name in the greeting?", "Что в примере подставляет имя в приветствие?"),
        options: [text("Hello", "Hello"), text("{name}", "{name}"), text("WriteLine", "WriteLine")],
        correct: 1,
        block: 3,
        why: text("In an interpolated string, braces enclose the expression to evaluate.", "В интерполированной строке в фигурных скобках указывают выражение."),
      },
    ],
  },
  {
    ...bindings.joins,
    questions: [
      {
        prompt: text('What does JOIN do with two related tables?', 'Что делает JOIN с двумя связанными таблицами?'),
        options: [
          text('Sorts both tables', 'Сортирует обе таблицы'),
          text('Combines rows from both tables', 'Объединяет строки из двух таблиц'),
          text('Renames their columns', 'Переименовывает столбцы'),
        ],
        correct: 1,
        block: 12,
        why: text('A join can show a product and its supplier together without changing either table.', 'Можно вывести товар и его поставщика в одной строке, не меняя исходные таблицы.'),
      },
      {
        prompt: text('Three products have supplier IDs 7, 7 and 9. How many match supplier 7?', 'У трёх товаров указаны номера поставщиков 7, 7 и 9. Сколько товаров соответствует поставщику 7?'),
        answer: '2',
        block: 22,
        why: text('The first two rows match ID 7. The third belongs to supplier 9.', 'В первых двух строках указан номер 7. Третий товар относится к поставщику 9.'),
      },
      {
        prompt: text('INNER JOIN keeps only matching pairs. What happens to a product with no matching supplier?', 'INNER JOIN оставляет только совпавшие пары. Что произойдёт с товаром, для которого нет поставщика?'),
        options: [
          text('It is absent from the result', 'Он не попадёт в результат'),
          text('It appears with every supplier', 'Он появится у каждого поставщика'),
          text('It is deleted from the table', 'Он удалится из таблицы'),
        ],
        correct: 0,
        block: 22,
        why: text('Without a match there is no pair to return. The product stays in its original table.', 'Без совпадения нет пары для вывода. В исходной таблице товар останется.'),
      },
      {
        prompt: text('LEFT JOIN keeps every row on the left. To include suppliers with no products, which table goes on the left?', 'LEFT JOIN сохраняет все строки слева. Какую таблицу поставить слева, чтобы увидеть даже поставщиков без товаров?'),
        options: [
          text('Products', 'Товары'),
          text('Suppliers', 'Поставщики'),
          text('Either table', 'Любую из двух'),
        ],
        correct: 1,
        block: 16,
        why: text('Start with suppliers. A missing product does not remove the supplier from the result.', 'Начните с поставщиков. Даже без совпадения с товаром поставщик останется в результате.'),
      },
      {
        prompt: text('After the join, keep suppliers whose names start with F and products over $10. Which row stays?', 'После соединения нужны поставщики с названием на F и товары дороже 10 $. Какая строка останется?'),
        options: [
          text('Falcon · $10', 'Falcon · 10 $'),
          text('Vega · $14', 'Vega · 14 $'),
          text('Fjord · $12', 'Fjord · 12 $'),
        ],
        correct: 2,
        block: 25,
        why: text('Only Fjord passes both filters. Falcon costs exactly $10, and Vega starts with V.', 'Оба условия выполнены только для Fjord. У Falcon цена ровно 10 $, а Vega начинается с V.'),
      },
    ],
  },
  {
    ...bindings.secrets,
    questions: [
      {
        prompt: text('A new development project needs a UserSecretsId. Which command adds it?', 'Новому проекту нужен UserSecretsId для локальной разработки. Какая команда его добавит?'),
        options: [text('dotnet user-secrets init', 'dotnet user-secrets init'), text('dotnet user-secrets list', 'dotnet user-secrets list'), text('dotnet user-secrets clear', 'dotnet user-secrets clear')],
        correct: 0,
        why: text('init assigns an ID to the project. list reads existing entries and clear removes them.', 'init назначает проекту идентификатор. list выводит записи, а clear удаляет их.'),
      },
      {
        prompt: text('Convert Movies:ServiceApiKey to a portable environment variable name. Keep the casing. Enter the name only.', 'Преобразуйте Movies:ServiceApiKey в имя переменной окружения для разных платформ. Сохраните регистр и введите только имя.'),
        answer: 'Movies__ServiceApiKey',
        why: text('The configuration provider converts a double underscore to a colon. A single underscore would change the key.', 'Провайдер конфигурации заменяет двойное подчёркивание на двоеточие. Одинарное изменит ключ.'),
      },
      {
        prompt: text('A teammate proposes using Secret Manager as the production vault. Which limitation matters?', 'Коллега предлагает хранить секреты рабочей среды в Secret Manager. Какое ограничение важно?'),
        options: [text('It cannot store nested keys', 'Нет вложенных ключей'), text('It stores values unencrypted', 'Значения хранятся без шифрования'), text('It commits every value to Git', 'Каждое значение попадает в Git')],
        correct: 1,
        why: text('Keeping development values outside the project helps avoid commits. It does not encrypt them.', 'Хранение вне проекта снижает риск случайного коммита, но не шифрует значения.'),
      },
      {
        prompt: text("Which command stores a new development secret?", "Какая команда сохраняет новый секрет для разработки?"),
        options: [text("dotnet user-secrets list", "dotnet user-secrets list"), text("dotnet user-secrets set", "dotnet user-secrets set"), text("dotnet user-secrets remove", "dotnet user-secrets remove")],
        correct: 1,
        why: text("set takes the key and its value.", "После set указывают ключ и значение."),
      },
      {
        prompt: text("Does moving a password to an environment variable encrypt it?", "Шифруется ли пароль при записи в переменную окружения?"),
        options: [text("Yes, on every restart", "Да, при каждом перезапуске"), text("Yes, when read by the app", "Да, при чтении приложением"), text("No, it may remain plain text", "Нет, он может остаться открытым текстом")],
        correct: 2,
        why: text("Keeping secrets out of source control is not the same as encrypting them.", "Пароль не попадает в исходный код, но это не означает, что он зашифрован."),
      },
    ],
  },
  {
    ...bindings.rabbit,
    questions: [
      {
        prompt: text('An order publisher received a positive confirm. What does it know?', 'Издатель заказа получил положительное подтверждение. Что теперь известно?'),
        options: [text('The consumer finished processing', 'Получатель завершил обработку'), text('The broker confirmed the publish', 'Брокер подтвердил публикацию'), text('The order was processed exactly once', 'Заказ обработан ровно один раз')],
        correct: 1,
        why: text('Publisher confirms cover publishing to the broker. A consumer acknowledges its delivery separately.', 'Подтверждение издателю касается публикации в брокер. Получатель отдельно подтверждает доставку.'),
      },
      {
        prompt: text('A worker commits an order, then its channel closes before the manual acknowledgement. What must the worker handle?', 'Обработчик сохранил заказ, но канал закрылся до ручного подтверждения. К чему нужно быть готовым?'),
        options: [text('The publisher loses its confirm', 'Подтверждение издателю отменится'), text('The database rolls back automatically', 'База автоматически отменит запись'), text('The same delivery may be repeated', 'Сообщение может прийти повторно')],
        correct: 2,
        why: text('An unacknowledged delivery can return to the queue. Reprocessing must not create a second order.', 'Неподтверждённое сообщение может вернуться в очередь. Повторная обработка не должна создать второй заказ.'),
      },
      {
        prompt: text('Channel 3 delivered a message with delivery tag 7. Which channel must acknowledge it? Enter the channel number.', 'Канал 3 доставил сообщение с меткой 7. По какому каналу нужно отправить подтверждение? Введите номер канала.'),
        answer: '3',
        why: text('A delivery tag is scoped to its channel. The tag is 7, but the channel is 3.', 'Метка доставки действует в пределах одного канала. Метка равна 7, а номер канала — 3.'),
      },
      {
        prompt: text("Which method positively acknowledges a delivery?", "Как подтвердить успешную обработку сообщения?"),
        options: [text("basic.nack", "basic.nack"), text("basic.reject", "basic.reject"), text("basic.ack", "basic.ack")],
        correct: 2,
        why: text("The consumer uses basic.ack to signal successful processing.", "Потребитель сообщает об успехе с помощью basic.ack."),
      },
      {
        prompt: text("Reject a message and put it back in the queue. Which flag do you use?", "Какой флаг при отказе возвращает сообщение в очередь?"),
        options: [text("requeue=true", "requeue=true"), text("requeue=false", "requeue=false"), text("multiple=true", "multiple=true")],
        correct: 0,
        why: text("requeue controls whether the broker queues the rejected delivery again.", "Флаг requeue управляет повторной постановкой отклонённого сообщения в очередь."),
      },
    ],
  },
  {
    ...bindings.retry,
    questions: [
      {
        prompt: text('A service is briefly overloaded. What retry policy reduces extra load?', 'Сервис временно перегружен. Какая стратегия повторов снизит дополнительную нагрузку?'),
        options: [text('Retry immediately without a limit', 'Повторять сразу без ограничения'), text('Start ten parallel requests', 'Запустить десять параллельных запросов'), text('Limit retries and increase the delay', 'Ограничить повторы и увеличивать задержку')],
        correct: 2,
        why: text('Backoff gives the service time to recover. A limit keeps the operation bounded.', 'Задержка даёт сервису время восстановиться. Лимит ограничивает число запросов.'),
      },
      {
        prompt: text('An initial request permits two retries. Another layer also retries that entire operation twice. If every call fails, how many requests reach the service? Enter a number.', 'Запрос можно повторить дважды. Внешний слой тоже дважды повторяет всю операцию. Сколько запросов дойдёт до сервиса, если все завершатся ошибкой? Введите число.'),
        answer: '9',
        why: text('Each layer makes three attempts including the original: 3 × 3 = 9. Avoid stacking retry policies.', 'На каждом уровне три попытки с учётом первой: 3 × 3 = 9. Лучше управлять повторами на одном уровне.'),
      },
      {
        prompt: text('A service creates just one order per operation ID. A timeout leaves you unsure whether it saved the order. How can you retry without a duplicate?', 'Сервис создаёт один заказ на каждый идентификатор операции. Из-за тайм-аута неизвестно, сохранился ли заказ. Как повторить запрос без дубликата?'),
        options: [text('Reuse the original operation ID', 'Повторить с прежним идентификатором операции'), text('Generate a new operation ID', 'Создать новый идентификатор операции'), text('Wait exactly one minute', 'Подождать ровно минуту')],
        correct: 0,
        why: text('A timeout does not prove failure. Recognizing the same operation prevents a duplicate side effect.', 'Тайм-аут не доказывает сбой. Распознавание той же операции предотвращает повторное создание заказа.'),
      },
      {
        prompt: text("Which failure is most likely to clear on its own?", "Какая ошибка скорее всего исчезнет сама?"),
        options: [text("A brief network outage", "Краткий обрыв связи"), text("An invalid password", "Неверный пароль"), text("A malformed address", "Некорректный адрес")],
        correct: 0,
        why: text("Retries help with transient faults, not invalid input.", "Повтор помогает при временном сбое, но не исправляет входные данные."),
      },
      {
        prompt: text("Repeated calls have reached the retry limit. What now?", "Лимит повторов исчерпан. Что дальше?"),
        options: [text("Reset the count and continue", "Обнулить счётчик и продолжить"), text("Return the failure to the caller", "Сообщить об ошибке вызывающему коду"), text("Treat the request as successful", "Считать запрос успешным")],
        correct: 1,
        why: text("A bounded policy stops trying when the budget is exhausted.", "Ограничение числа попыток не даёт повторять запрос бесконечно."),
      },
    ],
  },
  {
    ...bindings.clients,
    questions: [
      {
        prompt: text('Two APIs need different base addresses. Which option lets you select the configuration by name at runtime?', 'Два API используют разные базовые адреса. Что позволит выбрать конфигурацию по имени во время выполнения?'),
        options: [text('A named client for each API', 'Именованный клиент для каждого API'), text('One fixed client for both addresses', 'Один клиент с фиксированным адресом'), text('A new factory for every request', 'Новая фабрика при каждом запросе')],
        correct: 0,
        why: text('Each registration uses a separate name. The factory applies the settings for the requested name.', 'Каждая регистрация получает своё имя. Фабрика применяет настройки запрошенного клиента.'),
      },
      {
        prompt: text('Complete factory.____("StockLab") to get the named client. Enter the method name only.', 'Дополните factory.____("StockLab"), чтобы получить именованный клиент. Введите только имя метода.'),
        answer: 'CreateClient',
        why: text('CreateClient selects a registered configuration. AddHttpClient registers one at startup.', 'CreateClient выбирает зарегистрированную конфигурацию, а AddHttpClient регистрирует её при запуске.'),
      },
      {
        prompt: text('Callers should depend on QuotesClient rather than a string name. Which pattern fits?', 'Код должен зависеть от класса QuotesClient, а не от строкового имени. Какой подход подходит?'),
        options: [text('Select a client by name in every caller', 'Выбирать клиент по имени в каждом месте вызова'), text('Use a typed client that accepts HttpClient', 'Использовать типизированный клиент с HttpClient в конструкторе'), text('Store the name in a response header', 'Сохранить имя в заголовке ответа')],
        correct: 1,
        why: text('A typed client encapsulates the API operations and receives its configured HttpClient through DI.', 'Типизированный клиент объединяет операции API и получает настроенный HttpClient через DI.'),
      },
      {
        prompt: text("Which call registers the HTTP client factory?", "Какой вызов регистрирует фабрику HTTP-клиентов?"),
        options: [text("CreateClient", "CreateClient"), text("AddHttpClient", "AddHttpClient"), text("GetAsync", "GetAsync")],
        correct: 1,
        why: text("AddHttpClient registers the factory in the services collection.", "AddHttpClient добавляет фабрику в коллекцию служб."),
      },
      {
        prompt: text("What might pooled handlers share between clients?", "Что может стать общим для клиентов из-за повторного использования обработчиков?"),
        options: [text("Client names", "Имена клиентов"), text("Request URLs", "URL запросов"), text("CookieContainer", "CookieContainer")],
        correct: 2,
        why: text("The handler owns its cookie container. Reusing it can share cookies unintentionally.", "Контейнер cookie принадлежит обработчику, поэтому при его повторном использовании возможен нежелательный обмен cookie."),
      },
    ],
  },
]

// Each pair is English then Russian: prompt, answer, two distractors, feedback.
type Item = [string, string, string, string, string, string, string, string, string, string, number?]
const chapters = import.meta.glob<Record<string, Item[]>>('./lessons/*.json', { eager: true, import: 'default' })
for (const chapter of Object.values(chapters)) {
  for (const [concept, items] of Object.entries(chapter)) {
    const binding = additionalBindings[concept]
    if (!binding) throw new Error('Unpinned lesson: ' + concept)
    // Stable across renders and language changes, without always giving the first option away.
    const seed = binding.sources[0].id.replaceAll('-', '')
    const positions = [0, 1, 2, 0, 1].map(n => (n + parseInt(seed[0], 16)) % 3)
    for (let i = positions.length - 1; i > 0; i--) {
      const j = parseInt(seed.slice(i * 2, i * 2 + 2), 16) % (i + 1)
      ;[positions[i], positions[j]] = [positions[j], positions[i]]
    }
    const questions = items.map(([en, ru, a, b, c, d, e, f, why, reason, block], index) => {
      const correct = positions[index]
      const options = [text(c, d), text(e, f)]
      options.splice(correct, 0, text(a, b))
      return { prompt: text(en, ru), options, correct, why: text(why, reason), block }
    })
    lessonSets.push({ ...binding, questions })
  }
}

const byVersion = new Map(lessonSets.flatMap(set => set.sources.map(item => [item.id, set] as const)))
export const exercisesFor = (materialVersionId: string) => byVersion.get(materialVersionId.toLowerCase())

export function matches(question: Exercise, input: string) {
  return 'options' in question ? input === String(question.correct) : input.trim() === question.answer
}
