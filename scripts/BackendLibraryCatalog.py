"""Reviewed concept inventory for backend work; no exercises or agent policy.

Keys never encode the display language. Evidence paths are repository-relative;
common additions are explicitly distinguished from observed implementations.
"""

SECTIONS = []
CONCEPTS = []

PROJECTS = {
    'sensei': dict(root='Sensei++', files=['backend/src/Sensei.Host/Program.cs', 'backend/src/BuildingBlocks/Sensei.BuildingBlocks.Persistence/TransactionRunner.cs', 'backend/src/Sensei.Host/Authentication/AuthenticationSetup.cs']),
    'stocklab': dict(root='DB_5SEM', files=['StockLab/Program.cs', 'StockLab/Data/AppDbContext.cs', 'StockLab/Services/OrderMatchingService.cs']),
    'burmalda': dict(root='7sem/RIOT/burmalda', files=['src/BuildingBlocks/Burmalda.ServiceDefaults/MessageConsumer.cs', 'src/BuildingBlocks/Burmalda.ServiceDefaults/OutboxPublisher.cs', 'docker/Dockerfile', 'k8s/statefulsets.yaml', 'Jenkinsfile']),
}


def section(key, parent, en, ru, source, evidence, entries=''):
    SECTIONS.append(dict(key=key, parent=parent, en=en, ru=ru))
    for row in entries.strip().splitlines():
        if not row.strip(): continue
        parts = row.strip().split('|')
        slug, name, russian = parts[:3]
        CONCEPTS.append(dict(key=f'{key}-{slug}', parent=key, en=name, ru=russian,
                             source=parts[3] if len(parts) > 3 else source,
                             evidence=evidence, prerequisites=[]))


section('csharp-language-additions', 'csharp', 'Additional language mechanisms', 'Дополнительные механизмы языка', 'records', ['sensei', 'stocklab', 'burmalda'], '''
records|Records|Записи record|records
enums|Enumerations|Перечисления enum|enums
patterns|Pattern matching|Сопоставление с образцом|patterns
extensions|Extension methods|Методы расширения|extensions
attributes|Attributes|Атрибуты|attributes
equality|Equality semantics|Семантика равенства|equality
immutability|Immutable data|Неизменяемые данные|records
tuples|Value tuples|Кортежи значений|tuples
iterators|Iterator methods and yield|Итераторы и yield|iterators
async-enumeration|Asynchronous enumeration|Асинхронное перечисление|async-streams
''')
section('dotnet', None, '.NET', '.NET', None, [])
section('dotnet-runtime', 'dotnet', 'Runtime and synchronization', 'Среда выполнения и синхронизация', 'sync', ['sensei', 'stocklab', 'burmalda'], '''
assemblies|.NET assemblies|Сборки .NET|assemblies
gc|Garbage collection|Сборка мусора|gc
resources|Managed and unmanaged resources|Управляемые и неуправляемые ресурсы|resources
async-disposal|Asynchronous resource disposal|Асинхронное освобождение ресурсов|async-disposal
reflection|Reflection|Рефлексия|reflection
pool|Managed thread pool|Управляемый пул потоков|thread-pool
tasks-threads|Tasks and threads|Задачи и потоки|tpl
races|Race conditions|Состояния гонки
monitor|Monitor and lock|Monitor и lock|sync#monitor-class
semaphore|SemaphoreSlim|SemaphoreSlim|sync#semaphore-and-semaphoreslim-classes
concurrent|Concurrent collections|Потокобезопасные коллекции|concurrent
channels|Channels and bounded queues|Каналы и ограниченные очереди|channels
shutdown|Graceful application shutdown|Корректное завершение приложения|shutdown
''')
section('dotnet-libraries', 'dotnet', 'Application libraries', 'Прикладные библиотеки', 'configuration', ['sensei', 'stocklab', 'burmalda'], '''
json|JSON serialization|Сериализация JSON|json
converters|Custom JSON converters|Пользовательские конвертеры JSON|json-converters
streams|Streams|Потоки ввода-вывода|io
files|File I/O|Работа с файлами|io
encoding|UTF-8 and character encoding|UTF-8 и кодировки символов|encoding
datetime|DateTime and DateTimeOffset|DateTime и DateTimeOffset|dates
decimal|Decimal precision and rounding|Точность decimal и округление|decimal
configuration|Configuration providers|Поставщики конфигурации
options|Options and configuration validation|Options и проверка конфигурации|options
hosted|Hosted services and background workers|Размещаемые службы и фоновые обработчики|hosted
mediatr|MediatR notifications|Уведомления MediatR|mediatr
fluentvalidation|FluentValidation rules|Правила FluentValidation|fluentvalidation
hangfire-storage|Hangfire persistent jobs|Сохраняемые задания Hangfire|hangfire
hangfire-recurring|Hangfire recurring jobs|Повторяющиеся задания Hangfire|hangfire
hangfire-retries|Hangfire retries|Повторные попытки Hangfire|hangfire
hangfire-overlap|Overlapping background jobs|Пересечение фоновых заданий|hangfire
''')
section('aspnet-requests', 'csharp-30-aspnet', 'Request processing', 'Обработка запросов', 'routing', ['sensei', 'stocklab', 'burmalda'], '''
hosting|ASP.NET Core hosting|Размещение ASP.NET Core|hosting
kestrel|Kestrel web server|Веб-сервер Kestrel|kestrel
pipeline-order|Middleware ordering|Порядок middleware|hosting
routing|Endpoint routing|Маршрутизация конечных точек
groups|Route groups|Группы маршрутов
controllers|API controllers|Контроллеры API|controllers
binding|Model binding|Привязка модели|binding
validation|Request validation|Проверка входных данных|validation
filters|Endpoint filters|Фильтры конечных точек|filters
exceptions|HTTP exception handling|Обработка исключений HTTP|errors
problems|Problem Details|Problem Details|errors
request-cancellation|Request cancellation|Отмена HTTP-запроса|http
uploads|File uploads|Загрузка файлов|uploads
body-limits|Request body limits|Ограничения тела запроса|uploads
health|Application health checks|Проверки состояния приложения|health
rate-limit|HTTP rate limiting|Ограничение частоты HTTP-запросов|rate-limiting
httpclient-factory|IHttpClientFactory|IHttpClientFactory|http-clients
''')
section('sql', None, 'SQL and relational databases', 'SQL и реляционные базы данных', None, [])
section('sql-modeling', 'sql', 'Relational modeling', 'Реляционная модель', 'sql-model', ['sensei', 'stocklab', 'burmalda'], '''
tables|Relational tables|Реляционные таблицы
keys|Primary and foreign keys|Первичные и внешние ключи
relationships|Relational cardinality|Кардинальность связей
normalization|Database normalization|Нормализация базы данных|normalization
null|NULL and three-valued logic|NULL и трёхзначная логика|sql-null
''')
section('sql-queries', 'sql', 'Queries and indexes', 'Запросы и индексы', 'sql-select', ['sensei', 'stocklab', 'burmalda'], '''
select|SELECT and filtering|SELECT и фильтрация
insert|INSERT|INSERT|sql-crud
update|UPDATE|UPDATE|sql-update
delete|DELETE|DELETE|sql-delete
joins|SQL joins|Соединения SQL|sql-joins
aggregation|Aggregate functions|Агрегатные функции|sql-group
grouping|GROUP BY and HAVING|GROUP BY и HAVING|sql-group
subqueries|Subqueries|Подзапросы|sql-subqueries
exists|EXISTS predicates|Предикаты EXISTS|sql-exists
cte|Common table expressions|Общие табличные выражения CTE|sql-cte
windows|Window functions|Оконные функции|sql-window
sets|SQL set operations|Операции над множествами SQL|sql-union
sorting|ORDER BY|ORDER BY|sql-sort
pagination|SQL pagination|Пагинация SQL|sql-sort
views|Database views|Представления базы данных|sql-views
indexes|Database indexes|Индексы базы данных|sql-indexes
plans|Query execution plans|Планы выполнения запросов|sql-plans
parameters|Parameterized SQL|Параметризованные SQL-запросы|sql-parameters
''')
section('sql-transactions', 'sql', 'Concurrency and database programming', 'Конкурентный доступ и программирование БД', 'sql-locking', ['sensei', 'stocklab', 'burmalda'], '''
acid|ACID properties|Свойства ACID|sql-transactions
commit|Commit and rollback|Фиксация и откат|sql-transactions
savepoints|Transaction savepoints|Точки сохранения транзакции|sql-savepoints
isolation|Transaction isolation levels|Уровни изоляции транзакций|sql-isolation
anomalies|Transaction read anomalies|Аномалии чтения в транзакциях|sql-isolation
lost-updates|Lost updates|Потерянные обновления
optimistic|Optimistic concurrency|Оптимистический конкурентный доступ
pessimistic|Pessimistic concurrency|Пессимистический конкурентный доступ
row-locks|Row-level locks|Блокировки строк
deadlocks|Database deadlocks|Взаимоблокировки БД
retries|Transaction retry boundaries|Границы повторения транзакций|ef-concurrency
procedures|Stored procedures|Хранимые процедуры|sql-procedures
functions|Database functions|Функции базы данных|sql-functions
triggers|Database triggers|Триггеры базы данных|sql-triggers
permissions|Database permissions|Права доступа к базе данных|sql-permissions
''')
section('databases', None, 'Database engines', 'СУБД', None, [])
section('postgresql', 'databases', 'PostgreSQL', 'PostgreSQL', 'pg-mvcc', ['sensei', 'stocklab', 'burmalda'], '''
mvcc|PostgreSQL MVCC|MVCC в PostgreSQL
isolation|PostgreSQL transaction isolation|Изоляция транзакций PostgreSQL|pg-isolation
for-update|PostgreSQL SELECT FOR UPDATE|SELECT FOR UPDATE в PostgreSQL|pg-locks
skip-locked|PostgreSQL SKIP LOCKED|SKIP LOCKED в PostgreSQL|pg-locks
advisory|PostgreSQL advisory locks|Рекомендательные блокировки PostgreSQL|pg-locks
upsert|PostgreSQL ON CONFLICT|ON CONFLICT в PostgreSQL|pg-upsert
jsonb|PostgreSQL JSONB|JSONB в PostgreSQL|pg-json
partial-indexes|PostgreSQL partial indexes|Частичные индексы PostgreSQL|pg-indexes
composite-indexes|PostgreSQL composite indexes|Составные индексы PostgreSQL|pg-indexes
explain|PostgreSQL EXPLAIN ANALYZE|EXPLAIN ANALYZE в PostgreSQL|pg-explain
vacuum|PostgreSQL vacuum|Vacuum в PostgreSQL|pg-vacuum
connections|PostgreSQL connection management|Управление подключениями PostgreSQL|pg-pooling
wal|PostgreSQL write-ahead log|Журнал WAL PostgreSQL|pg-wal
streaming|PostgreSQL streaming replication|Потоковая репликация PostgreSQL|pg-replication
lag|PostgreSQL replication lag|Задержка репликации PostgreSQL|pg-monitoring
replicas|PostgreSQL read replicas|Реплики PostgreSQL для чтения|pg-replication
failover|PostgreSQL failover|Переключение PostgreSQL при отказе|pg-replication
fencing|PostgreSQL writer fencing|Изоляция прежнего primary PostgreSQL|pg-replication
backup|PostgreSQL backup and restore|Резервное копирование и восстановление PostgreSQL|pg-backup
''')
section('sqlserver', 'databases', 'SQL Server', 'SQL Server', 'tsql', [], '''
batches|T-SQL batches|Пакеты T-SQL
identity|SQL Server IDENTITY|IDENTITY в SQL Server|sql-identity
sequences|SQL Server sequences|Последовательности SQL Server|sql-sequence
clustered|Clustered and nonclustered indexes|Кластерные и некластерные индексы|sql-indexes
included|Included index columns|Включённые столбцы индекса|sql-indexes
plans|SQL Server execution plans|Планы выполнения SQL Server|sql-plans
procedures|T-SQL stored procedures|Хранимые процедуры T-SQL|sql-procedures
errors|T-SQL transaction error handling|Обработка ошибок транзакций T-SQL|sql-trycatch
snapshot|SQL Server snapshot isolation|Изоляция снимков SQL Server|sql-isolation
rowversion|SQL Server rowversion|rowversion в SQL Server|sql-rowversion
''')
section('sqlite', 'databases', 'SQLite', 'SQLite', 'sqlite', ['burmalda'], '''
embedded|Embedded database lifecycle|Жизненный цикл встроенной БД
connections|SQLite connection ownership|Владение подключением SQLite
writers|SQLite write serialization|Последовательное выполнение записей SQLite|sqlite-transactions
locking|SQLite locking|Блокировки SQLite|sqlite-transactions
wal|SQLite WAL mode|Режим WAL SQLite|sqlite-transactions
busy|SQLite busy handling|Обработка занятости SQLite|sqlite-errors
foreign-keys|SQLite foreign-key enforcement|Контроль внешних ключей SQLite
files|SQLite database-file persistence|Сохранение файлов базы SQLite
''')
section('mongodb', 'databases', 'MongoDB', 'MongoDB', 'mongodb', [], '''
documents|MongoDB documents and BSON|Документы MongoDB и BSON
collections|MongoDB collections|Коллекции MongoDB
modeling|Embedded and referenced MongoDB data|Вложенные данные и ссылки MongoDB
crud|MongoDB CRUD|CRUD в MongoDB
aggregation|MongoDB aggregation pipelines|Конвейеры агрегации MongoDB
indexes|MongoDB indexes|Индексы MongoDB
validation|MongoDB schema validation|Проверка схемы MongoDB
atomicity|MongoDB single-document atomicity|Атомарность одного документа MongoDB
transactions|MongoDB multi-document transactions|Многодокументные транзакции MongoDB
replicas|MongoDB replica sets|Наборы реплик MongoDB
sharding|MongoDB sharding|Шардирование MongoDB
''')
section('data-access', None, '.NET data access', 'Доступ к данным в .NET', None, [])
section('efcore-additions', 'csharp-40-efcore', 'Modeling, queries and persistence', 'Модели, запросы и сохранение', 'ef-model', ['sensei', 'stocklab', 'burmalda'], '''
model|EF Core model configuration|Настройка модели EF Core
relationships|EF Core relationships|Связи EF Core|ef-relations
cascade|EF Core cascade deletion|Каскадное удаление EF Core|ef-cascade
migrations|EF Core migrations|Миграции EF Core|ef-migrations
seeding|EF Core data seeding|Начальные данные EF Core|ef-seeding
translation|EF Core query translation|Трансляция запросов EF Core|ef-query
loading|EF Core loading strategies|Стратегии загрузки EF Core|ef-loading
n-plus-one|EF Core N+1 queries|Проблема N+1 в EF Core|ef-performance
split|EF Core split queries|Разделённые запросы EF Core|ef-split
concurrency|EF Core concurrency tokens|Токены конкурентного доступа EF Core|ef-concurrency
transactions|EF Core explicit transactions|Явные транзакции EF Core|ef-transactions
raw-sql|EF Core raw SQL|SQL-запросы в EF Core|ef-sql
lifetime|DbContext lifetime|Время жизни DbContext|ef-lifetime
factory|IDbContextFactory|IDbContextFactory|ef-lifetime
''')
section('ado', 'data-access', 'ADO.NET and Dapper', 'ADO.NET и Dapper', 'ado', ['burmalda'], '''
connections|ADO.NET connections|Подключения ADO.NET
commands|ADO.NET commands|Команды ADO.NET
parameters|ADO.NET parameters|Параметры ADO.NET|sql-parameters
readers|ADO.NET data readers|Чтение данных ADO.NET
transactions|ADO.NET transactions|Транзакции ADO.NET
pooling|ADO.NET connection pooling|Пул подключений ADO.NET|ado-pooling
cancellation|Data-access cancellation|Отмена операций доступа к данным
dapper-mapping|Dapper object mapping|Сопоставление объектов Dapper|dapper
dapper-buffering|Dapper query buffering|Буферизация запросов Dapper|dapper
''')
section('networking', None, 'Networking', 'Сети', None, [])
section('network-foundations', 'networking', 'Network foundations', 'Основы сетевого взаимодействия', 'networking', ['sensei', 'stocklab', 'burmalda'], '''
ip|IP addresses|IP-адреса
ports|Network ports|Сетевые порты
dns|DNS resolution|Разрешение имён DNS
tcp-udp|TCP and UDP|TCP и UDP|sockets
sockets|Network sockets|Сетевые сокеты|sockets
streams|TCP byte streams|Поток байтов TCP|sockets
framing|Message framing|Границы сообщений|sockets
connections|Connection lifecycle|Жизненный цикл соединения|sockets
tls|TLS|TLS|tls
certificates|TLS certificates|Сертификаты TLS|tls
proxies|Forward proxies|Прямые прокси|proxy
reverse-proxies|Reverse proxies|Обратные прокси|proxy
load-balancing|Load balancing|Балансировка нагрузки|proxy
''')
section('http', None, 'HTTP and APIs', 'HTTP и API', None, [])
section('http-semantics', 'http', 'HTTP semantics', 'Семантика HTTP', 'http', ['sensei', 'stocklab', 'burmalda'], '''
methods|HTTP methods|Методы HTTP
safety|Safe HTTP operations|Безопасные HTTP-операции|rest
idempotency|HTTP method idempotency|Идемпотентность HTTP-методов|rest
status|HTTP status codes|Коды состояния HTTP|rest
headers|HTTP headers|Заголовки HTTP
media-types|HTTP media types|Типы содержимого HTTP|rest
cookies|HTTP cookies|Куки HTTP|cookies
caching|HTTP caching|Кэширование HTTP|http-cache
conditions|Conditional HTTP requests|Условные HTTP-запросы|rest
etag|ETag and If-Match|ETag и If-Match|rest
''')
section('api-design', 'http', 'API design', 'Проектирование API', 'rest', ['sensei', 'stocklab', 'burmalda'], '''
rest|REST constraints|Ограничения REST
resources|Resource modeling|Моделирование ресурсов
contracts|JSON API contracts|Контракты JSON API
pagination|API pagination|Пагинация API
filtering|API filtering and sorting|Фильтрация и сортировка API
versioning|API versioning|Версионирование API
openapi|OpenAPI descriptions|Описания OpenAPI|openapi
keys|Idempotency keys|Ключи идемпотентности
timeouts|HTTP timeouts|Тайм-ауты HTTP|http
webhooks|Webhooks|Вебхуки|webhooks
''')
section('network-realtime', 'networking', 'Real-time communication and RPC', 'Обмен в реальном времени и RPC', 'signalr', ['stocklab'], '''
websockets|WebSockets|WebSockets|websockets
sse|Server-sent events|События сервера SSE
polling|Long polling|Длительный опрос
hubs|SignalR hubs|Хабы SignalR
groups|SignalR groups|Группы SignalR|signalr-groups
authentication|SignalR connection authentication|Аутентификация соединений SignalR|signalr-auth
reconnect|SignalR reconnect behavior|Переподключение SignalR
rpc|Remote procedure calls|Удалённые вызовы процедур|grpc
grpc|gRPC services|Сервисы gRPC|grpc
protobuf|Protocol Buffers contracts|Контракты Protocol Buffers|grpc
streaming|gRPC unary and streaming calls|Унарные и потоковые вызовы gRPC|grpc-stream
deadlines|gRPC deadlines and cancellation|Сроки выполнения и отмена gRPC|grpc-deadline
compatibility|gRPC contract compatibility|Совместимость контрактов gRPC|grpc-version
''')
section('security', None, 'Application security', 'Безопасность приложений', None, [])
section('security-identity', 'security', 'Identity and permissions', 'Идентификация и права доступа', 'auth', ['sensei', 'stocklab', 'burmalda'], '''
authentication|Authentication|Аутентификация
authorization|Authorization|Авторизация|authz
sessions|Authentication sessions|Сеансы аутентификации|cookies
passwords|Password hashing and salts|Хеширование паролей и соль|passwords
jwt|JWT validation|Проверка JWT|jwt
claims|Identity claims|Утверждения claims|policies
roles|Role-based authorization|Авторизация по ролям|authz
policies|Policy-based authorization|Авторизация по политикам|policies
resources|Resource-based authorization|Авторизация доступа к ресурсу|resource-auth
oauth|OAuth 2.0|OAuth 2.0|oidc
oidc|OpenID Connect|OpenID Connect|oidc
pkce|Authorization code and PKCE|Код авторизации и PKCE|oidc
scopes|OAuth scopes|Области доступа OAuth|oidc
token-lifecycle|Token refresh and revocation|Обновление и отзыв токенов|oidc
''')
section('security-protection', 'security', 'Application protection', 'Защита приложения', 'csrf', ['sensei', 'stocklab'], '''
csrf|CSRF protection|Защита от CSRF
cors|CORS policy|Политика CORS|cors
cookies|Secure cookie settings|Параметры безопасных куки|cookies
injection|SQL injection prevention|Защита от SQL-инъекций|sql-parameters
secrets|Secret management|Управление секретами|secrets
data-protection|ASP.NET Core Data Protection|ASP.NET Core Data Protection|protection
logging|Sensitive-data redaction|Удаление чувствительных данных из журналов|logging-redaction
''')
section('messaging', None, 'Messaging', 'Обмен сообщениями', None, [])
section('messaging-mechanisms', 'messaging', 'Delivery and processing', 'Доставка и обработка', 'messaging', ['stocklab', 'burmalda'], '''
commands-events|Commands and events|Команды и события
in-process|In-process and broker communication|Внутрипроцессный обмен и брокеры
queues|Message queues|Очереди сообщений|competing
pubsub|Publish and subscribe|Публикация и подписка|pubsub
consumers|Competing consumers|Конкурирующие потребители|competing
guarantees|Message delivery guarantees|Гарантии доставки сообщений|competing
acknowledgements|Message acknowledgements|Подтверждение сообщений|rabbitmq
redelivery|Message redelivery|Повторная доставка сообщений|rabbitmq
ordering|Message ordering|Порядок сообщений|competing
idempotency|Idempotent consumers|Идемпотентные потребители
deduplication|Message deduplication|Дедупликация сообщений
outbox|Transactional outbox|Транзакционный outbox|outbox
inbox|Transactional inbox|Транзакционный inbox|outbox
retries|Delayed message retries|Отложенные повторные попытки|retry
poison|Poison messages|Необрабатываемые сообщения|competing
dead-letters|Dead-letter processing|Обработка недоставленных сообщений|rabbit-dlx
backpressure|Messaging backpressure|Обратное давление при обмене|channels
correlation|Message correlation identifiers|Идентификаторы корреляции сообщений|tracing
schemas|Message-schema evolution|Эволюция схем сообщений|messaging
''')
section('rabbitmq', 'messaging', 'RabbitMQ', 'RabbitMQ', 'rabbitmq', ['burmalda'], '''
amqp|AMQP|AMQP|rabbit-topology
channels|RabbitMQ connections and channels|Подключения и каналы RabbitMQ
exchanges|RabbitMQ exchanges|Обменники RabbitMQ|rabbit-topology
bindings|RabbitMQ bindings|Привязки RabbitMQ|rabbit-topology
routing|RabbitMQ routing keys|Ключи маршрутизации RabbitMQ|rabbit-topology
exchange-types|Direct, topic and fanout exchanges|Обменники direct, topic и fanout|rabbit-topology
durability|RabbitMQ queue durability|Сохранность очередей RabbitMQ
persistence|RabbitMQ persistent messages|Сохраняемые сообщения RabbitMQ
acks|RabbitMQ consumer acknowledgements|Подтверждения потребителей RabbitMQ
confirms|RabbitMQ publisher confirms|Подтверждения публикации RabbitMQ
prefetch|RabbitMQ prefetch|Prefetch в RabbitMQ
dlx|RabbitMQ dead-letter exchanges|Обменники недоставленных сообщений RabbitMQ|rabbit-dlx
ttl|RabbitMQ message TTL|Время жизни сообщений RabbitMQ|rabbit-ttl
''')
section('kafka', 'messaging', 'Apache Kafka', 'Apache Kafka', 'kafka-topics', [], '''
topics|Kafka topics|Топики Kafka
partitions|Kafka partitions|Разделы Kafka
keys|Kafka message keys|Ключи сообщений Kafka
offsets|Kafka offsets|Смещения Kafka|kafka-consumers
groups|Kafka consumer groups|Группы потребителей Kafka|kafka-consumers
assignment|Kafka partition assignment|Распределение разделов Kafka|kafka-consumers
commits|Kafka offset commits|Фиксация смещений Kafka|kafka-consumers
replay|Kafka replay|Повторное чтение Kafka|kafka-consumers
retention|Kafka retention|Срок хранения Kafka
compaction|Kafka log compaction|Компактация журнала Kafka|kafka-delivery
ordering|Kafka ordering boundaries|Границы порядка Kafka
lag|Kafka consumer lag|Отставание потребителей Kafka|kafka-consumers
idempotency|Kafka idempotent producers|Идемпотентные производители Kafka|kafka-delivery
transactions|Kafka transaction boundaries|Границы транзакций Kafka|kafka-delivery
''')
section('architecture', None, 'Architecture and distributed systems', 'Архитектура и распределённые системы', None, [])
section('architecture-boundaries', 'architecture', 'Application boundaries', 'Границы приложения', 'architecture', ['sensei', 'stocklab', 'burmalda'], '''
layers|Layered architecture|Многослойная архитектура
modular|Modular monolith|Модульный монолит
microservices|Microservice boundaries|Границы микросервисов|boundaries
inversion|Dependency inversion|Инверсия зависимостей
repositories|Repository pattern|Шаблон Repository|repository
unit-of-work|Unit of work|Единица работы|repository
events|Domain events|Доменные события|domain-events
cqrs|CQRS|CQRS|cqrs
state-machines|Application state machines|Конечные автоматы приложения|saga
''')
section('architecture-resilience', 'architecture', 'Consistency and resilience', 'Согласованность и устойчивость', 'retry', ['sensei', 'burmalda'], '''
sagas|Sagas and compensation|Саги и компенсация|saga
eventual|Eventual consistency|Согласованность в конечном счёте|consistency
partial-failure|Partial failures|Частичные отказы|faults
retry|Retry policies|Политики повторных попыток
backoff|Exponential backoff and jitter|Экспоненциальная задержка и jitter
circuits|Circuit breaker|Предохранитель Circuit breaker|circuit
bulkheads|Bulkhead isolation|Изоляция Bulkhead|bulkhead
locks|Distributed locks|Распределённые блокировки|locks
leases|Distributed leases|Распределённые аренды|locks
clock-skew|Clock skew|Расхождение часов|locks
scaling|Horizontal scaling|Горизонтальное масштабирование|scaling
stateless|Stateless services|Сервисы без состояния|scaling
''')
section('caching', None, 'Caching and Redis', 'Кэширование и Redis', None, [])
section('cache-mechanisms', 'caching', 'Cache behavior', 'Поведение кэша', 'cache', [], '''
local-distributed|Local and distributed caching|Локальное и распределённое кэширование|redis
aside|Cache-aside|Cache-aside
expiration|Cache expiration|Истечение срока кэша|memory-cache
invalidation|Cache invalidation|Инвалидация кэша
stampedes|Cache stampedes|Одновременное заполнение кэша
stale|Stale cached data|Устаревшие данные кэша
negative|Negative caching|Кэширование отсутствующих результатов
''')
section('redis', 'caching', 'Redis', 'Redis', 'redis-details', [], '''
structures|Redis data structures|Структуры данных Redis
atomicity|Redis atomic operations|Атомарные операции Redis
eviction|Redis eviction|Вытеснение данных Redis
persistence|Redis persistence|Сохранение данных Redis
locks|Redis lock limitations|Ограничения блокировок Redis
integration|Redis IDistributedCache integration|Интеграция Redis через IDistributedCache|redis
''')
section('docker', None, 'Docker', 'Docker', None, [])
section('docker-build', 'docker', 'Images and builds', 'Образы и сборка', 'docker-build', ['stocklab', 'burmalda'], '''
images|Container images|Образы контейнеров|docker-images
containers|Containers|Контейнеры|docker
dockerfile|Dockerfile instructions|Инструкции Dockerfile
layers|Image layers and build cache|Слои образов и кэш сборки
multistage|Multi-stage Docker builds|Многоэтапная сборка Docker
context|Docker build context|Контекст сборки Docker
ignore|.dockerignore|.dockerignore
digests|Image tags and digests|Теги и дайджесты образов|docker-images
registries|Container registries|Реестры контейнеров|docker-images
''')
section('docker-runtime', 'docker', 'Runtime and Compose', 'Выполнение и Compose', 'docker-compose', ['stocklab', 'burmalda'], '''
environment|Container environment variables|Переменные окружения контейнера
ports|Container port publishing|Публикация портов контейнера
networks|Docker networks and DNS|Сети Docker и DNS
volumes|Docker volumes and bind mounts|Тома Docker и привязки каталогов
health|Container health checks|Проверки состояния контейнера
restart|Container restart policies|Политики перезапуска контейнера
dependencies|Compose dependency readiness|Готовность зависимостей Compose
termination|Container graceful termination|Корректное завершение контейнера|docker-build
''')
section('kubernetes', None, 'Kubernetes', 'Kubernetes', None, [])
section('k8s-workloads', 'kubernetes', 'Cluster objects and workloads', 'Объекты кластера и рабочие нагрузки', 'k8s-components', ['burmalda'], '''
components|Kubernetes cluster components|Компоненты кластера Kubernetes
namespaces|Kubernetes namespaces|Пространства имён Kubernetes|k8s-namespaces
labels|Kubernetes labels and selectors|Метки и селекторы Kubernetes|k8s-labels
pods|Kubernetes Pods|Поды Kubernetes|k8s-pods
deployments|Kubernetes Deployments|Развёртывания Kubernetes|k8s-deploy
replicasets|Kubernetes ReplicaSets|Наборы реплик Kubernetes|k8s-replicas
statefulsets|Kubernetes StatefulSets|StatefulSet в Kubernetes|k8s-stateful
jobs|Kubernetes Jobs|Задания Kubernetes|k8s-jobs
cronjobs|Kubernetes CronJobs|CronJob в Kubernetes|k8s-cron
rolling|Kubernetes rolling updates|Последовательные обновления Kubernetes|k8s-deploy
rollback|Kubernetes rollout rollback|Откат развёртывания Kubernetes|k8s-deploy
''')
section('k8s-operations', 'kubernetes', 'Networking, configuration and operations', 'Сети, конфигурация и эксплуатация', 'k8s-services', ['burmalda'], '''
services|Kubernetes Services|Сервисы Kubernetes
ingress|Kubernetes Ingress|Ingress в Kubernetes|k8s-ingress
configmaps|Kubernetes ConfigMaps|ConfigMap в Kubernetes|k8s-config
secrets|Kubernetes Secrets|Секреты Kubernetes|k8s-secrets
dns|Kubernetes service discovery|Обнаружение сервисов Kubernetes|k8s-dns
startup|Kubernetes startup probes|Стартовые пробы Kubernetes|k8s-probes
readiness|Kubernetes readiness probes|Пробы готовности Kubernetes|k8s-probes
liveness|Kubernetes liveness probes|Пробы работоспособности Kubernetes|k8s-probes
resources|Kubernetes requests and limits|Запросы и ограничения ресурсов Kubernetes|k8s-resources
hpa|Kubernetes HorizontalPodAutoscaler|HorizontalPodAutoscaler в Kubernetes|k8s-hpa
volumes|Kubernetes PV and PVC|PV и PVC в Kubernetes|k8s-volumes
accounts|Kubernetes service accounts|Сервисные учётные записи Kubernetes|k8s-accounts
rbac|Kubernetes RBAC|RBAC в Kubernetes|k8s-rbac
''')
section('observability', None, 'Observability', 'Наблюдаемость', None, [])
section('telemetry', 'observability', 'Logs, metrics and traces', 'Журналы, метрики и трассировки', 'otel', ['sensei', 'burmalda'], '''
logging|Structured logging|Структурированное журналирование|logging
levels|Log levels|Уровни журналирования|logging
correlation|Request correlation identifiers|Идентификаторы корреляции запросов|tracing
metrics|Application metrics|Метрики приложения|metrics
instruments|Counters, gauges and histograms|Счётчики, измерители и гистограммы|metrics
percentiles|Latency percentiles|Перцентили задержки|load-testing
tracing|Distributed tracing|Распределённая трассировка|tracing
spans|Spans and trace propagation|Интервалы и передача контекста трассировки|tracing
otel|OpenTelemetry and OTLP|OpenTelemetry и OTLP
prometheus|Prometheus metrics collection|Сбор метрик Prometheus
grafana|Grafana dashboards|Панели Grafana
readiness|Health versus readiness|Состояние и готовность|health
''')
section('performance', 'observability', 'Performance and reliability', 'Производительность и надёжность', 'load-testing', ['burmalda'], '''
throughput|Throughput and latency|Пропускная способность и задержка
saturation|Resource saturation|Насыщение ресурсов
profiling|Runtime profiling|Профилирование среды выполнения|profiling
load|Load testing|Нагрузочное тестирование
sli|Service-level indicators|Показатели уровня обслуживания SLI|slo
slo|Service-level objectives|Целевые показатели SLO|slo
budgets|Error budgets|Бюджеты ошибок|slo
''')
section('testing', None, 'Testing', 'Тестирование', None, [])
section('testing-backend', 'testing', 'Backend verification', 'Проверка серверного приложения', 'testing', ['sensei', 'burmalda'], '''
integration|Integration testing|Интеграционное тестирование|integration-tests
contracts|Contract testing|Контрактное тестирование|integration-tests
doubles|Test doubles|Тестовые двойники
database|Database test isolation|Изоляция тестовой базы данных|db-tests
containers|Container-based test dependencies|Контейнерные зависимости тестов|db-tests
time|Deterministic time in tests|Детерминированное время в тестах|time-tests
cancellation|Cancellation testing|Тестирование отмены
concurrency|Concurrent-operation testing|Тестирование конкурентных операций|faults
idempotency|Idempotency testing|Тестирование идемпотентности|faults
failures|Failure injection|Внедрение отказов|faults
migrations|Migration compatibility testing|Проверка совместимости миграций|ef-migrations
''')
section('git', None, 'Git', 'Git', None, [])
section('git-workflow', 'git', 'History and changes', 'История и изменения', 'git', ['sensei', 'stocklab', 'burmalda'], '''
tree|Working tree and index|Рабочее дерево и индекс
commits|Git commits|Коммиты Git
staged|Staged diffs|Индексированные изменения
branches|Git branches|Ветки Git
merge|Git merge|Слияние Git
rebase|Git rebase|Перебазирование Git
conflicts|Merge conflicts|Конфликты слияния
cherry-pick|Git cherry-pick|Git cherry-pick
undo|Git revert and reset|Git revert и reset
tags|Git tags|Теги Git
remotes|Git remotes|Удалённые репозитории Git
ignore|Git ignore rules|Правила исключений Git
line-endings|Git line endings|Окончания строк в Git
''')
section('cicd', None, 'CI/CD', 'CI/CD', None, [])
section('cicd-pipelines', 'cicd', 'Build and delivery pipelines', 'Конвейеры сборки и доставки', 'cicd', ['sensei', 'burmalda'], '''
stages|CI/CD pipeline stages|Этапы конвейера CI/CD
artifacts|Build artifacts|Артефакты сборки|pipeline-artifacts
cache|Pipeline dependency caching|Кэширование зависимостей в конвейере|pipeline-cache
secrets|Pipeline secrets|Секреты конвейера|pipeline-secrets
images|Pipeline image publication|Публикация образов в конвейере|docker-images
environments|Deployment environments|Окружения развёртывания
credentials|Deployment credentials|Учётные данные развёртывания|pipeline-secrets
smoke|Deployment smoke checks|Проверки после развёртывания|integration-tests
rollback|Deployment rollback|Откат развёртывания|k8s-deploy
github|GitHub Actions workflows|Рабочие процессы GitHub Actions|github-actions
jenkins|Jenkins pipelines|Конвейеры Jenkins|jenkins
''')

# Reparent existing objects; changing a key would disconnect saved knowledge.
REPARENT = {
    'csharp-30-aspnet': None,
    'csharp-40-efcore': 'data-access',
    'csharp-50-data': 'sql',
    'csharp-50-01-constraints': 'csharp-50-data',
    'csharp-50-02-transactions': 'sql-transactions',
    'csharp-60-testing': 'testing',
    'csharp-30-aspnet-01-01-http': 'http-semantics',
    'csharp-30-aspnet-03-di': 'dotnet-libraries',
}

# Only concrete mechanism dependencies. No course-order prerequisite chains.
DEPENDENCIES = {
    'postgresql-for-update': ['sql-transactions-row-locks'],
    'postgresql-skip-locked': ['postgresql-for-update'],
    'postgresql-streaming': ['postgresql-wal'],
    'postgresql-lag': ['postgresql-streaming'],
    'efcore-additions-concurrency': ['sql-transactions-optimistic'],
    'efcore-additions-transactions': ['csharp-50-02-transactions'],
    'messaging-mechanisms-outbox': ['csharp-50-02-transactions', 'messaging-mechanisms-idempotency'],
    'messaging-mechanisms-inbox': ['csharp-50-02-transactions', 'messaging-mechanisms-deduplication'],
    'architecture-resilience-sagas': ['csharp-50-02-transactions', 'messaging-mechanisms-commands-events'],
    'security-identity-pkce': ['security-identity-oauth'],
    'http-semantics-etag': ['http-semantics-conditions'],
    'k8s-operations-hpa': ['k8s-operations-resources'],
    'k8s-workloads-statefulsets': ['k8s-operations-volumes'],
}
for item in CONCEPTS:
    item['prerequisites'] = DEPENDENCIES.get(item['key'], [])
    if item['source'].split('#')[0] in {'dapper', 'grpc', 'grpc-stream', 'grpc-deadline', 'grpc-version'}:
        item['evidence'] = []
