"""Source locations, not generated translations. Each locale is fetched separately.

Only the providers with an explicit reuse licence are eligible for body import.
Other sources remain independently verified external references in the register.
"""

SOURCES = {}


def microsoft(key, path, metanit=None):
    repository = ('dotnet/AspNetCore.Docs' if path.startswith('aspnet/') else
                  'dotnet/EntityFramework.Docs' if path.startswith('ef/') else
                  'MicrosoftDocs/sql-docs' if path.startswith('sql/') else
                  'MicrosoftDocs/azure-devops-docs' if path.startswith('azure/devops/') else
                  'MicrosoftDocs/azure-docs' if path.startswith('azure/') else
                  'MicrosoftDocs/SupportArticles-docs' if path.startswith('office/') else 'dotnet/docs')
    SOURCES[key] = dict(provider='Microsoft', license='CC-BY-4.0',
                        licenseUrl='https://github.com/' + repository + '/blob/main/LICENSE',
                        en='https://learn.microsoft.com/en-us/' + path,
                        ru='https://learn.microsoft.com/ru-ru/' + path, metanit=metanit)


def kubernetes(key, path):
    SOURCES[key] = dict(provider='Kubernetes contributors', license='CC-BY-4.0',
                        licenseUrl='https://github.com/kubernetes/website/blob/main/LICENSE',
                        en='https://kubernetes.io/docs/' + path,
                        ru='https://kubernetes.io/ru/docs/' + path)


def reference(key, provider, en, ru=None, metanit=None):
    SOURCES[key] = dict(provider=provider, license='reference-only', en=en, ru=ru, metanit=metanit)


CS = 'https://metanit.com/sharp/tutorial/'
ASP = 'https://metanit.com/sharp/aspnet6/'
EF = 'https://metanit.com/sharp/efcore/'
SQL = 'https://metanit.com/sql/postgresql/'
NET = 'https://metanit.com/sharp/net/'

microsoft('records', 'dotnet/csharp/language-reference/builtin-types/record', CS)
microsoft('enums', 'dotnet/csharp/language-reference/builtin-types/enum', CS)
microsoft('patterns', 'dotnet/csharp/language-reference/operators/patterns', CS)
microsoft('extensions', 'dotnet/csharp/programming-guide/classes-and-structs/extension-methods', CS)
microsoft('attributes', 'dotnet/csharp/advanced-topics/reflection-and-attributes/', CS)
microsoft('equality', 'dotnet/csharp/programming-guide/statements-expressions-operators/equality-comparisons', CS)
microsoft('tuples', 'dotnet/csharp/language-reference/builtin-types/value-tuples', CS)
microsoft('iterators', 'dotnet/csharp/iterators', CS)
microsoft('async-streams', 'dotnet/csharp/asynchronous-programming/generate-consume-asynchronous-stream', CS)
microsoft('assemblies', 'dotnet/standard/assembly/', CS)
microsoft('gc', 'dotnet/standard/garbage-collection/fundamentals', CS)
microsoft('resources', 'dotnet/standard/garbage-collection/unmanaged', CS)
microsoft('async-disposal', 'dotnet/standard/garbage-collection/implementing-disposeasync', CS)
microsoft('reflection', 'dotnet/fundamentals/reflection/reflection', CS)
microsoft('thread-pool', 'dotnet/standard/threading/the-managed-thread-pool', CS)
microsoft('tpl', 'dotnet/standard/parallel-programming/task-parallel-library-tpl', CS)
microsoft('sync', 'dotnet/standard/threading/overview-of-synchronization-primitives', CS)
microsoft('concurrent', 'dotnet/standard/collections/thread-safe/', CS)
microsoft('channels', 'dotnet/core/extensions/channels')
microsoft('shutdown', 'dotnet/core/extensions/generic-host')
microsoft('json', 'dotnet/standard/serialization/system-text-json/overview', CS)
microsoft('json-converters', 'dotnet/standard/serialization/system-text-json/converters-how-to', CS)
microsoft('io', 'dotnet/standard/io/', CS)
microsoft('encoding', 'dotnet/standard/base-types/character-encoding-introduction', CS)
microsoft('dates', 'dotnet/standard/datetime/choosing-between-datetime', CS)
microsoft('decimal', 'dotnet/csharp/language-reference/builtin-types/floating-point-numeric-types', CS)
microsoft('configuration', 'dotnet/core/extensions/configuration', ASP)
microsoft('options', 'dotnet/core/extensions/options', ASP)
microsoft('hosted', 'aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0', ASP)
reference('mediatr', 'MediatR', 'https://github.com/jbogard/MediatR')
reference('fluentvalidation', 'FluentValidation', 'https://docs.fluentvalidation.net/en/latest/')
reference('hangfire', 'Hangfire', 'https://docs.hangfire.io/en/latest/background-methods/index.html')
microsoft('hosting', 'aspnet/core/fundamentals/host/generic-host?view=aspnetcore-10.0', ASP)
microsoft('kestrel', 'aspnet/core/fundamentals/servers/kestrel/?view=aspnetcore-10.0', ASP)
microsoft('routing', 'aspnet/core/fundamentals/routing?view=aspnetcore-10.0', ASP)
microsoft('controllers', 'aspnet/core/web-api/?view=aspnetcore-10.0', ASP)
microsoft('binding', 'aspnet/core/mvc/models/model-binding?view=aspnetcore-10.0', ASP)
microsoft('validation', 'aspnet/core/mvc/models/validation?view=aspnetcore-10.0', ASP)
microsoft('filters', 'aspnet/core/fundamentals/minimal-apis/min-api-filters?view=aspnetcore-10.0', ASP)
microsoft('errors', 'aspnet/core/fundamentals/error-handling?view=aspnetcore-10.0', ASP)
microsoft('uploads', 'aspnet/core/mvc/models/file-uploads?view=aspnetcore-10.0', ASP)
microsoft('health', 'aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0', ASP)
microsoft('rate-limiting', 'aspnet/core/performance/rate-limit?view=aspnetcore-10.0', ASP)
microsoft('http-clients', 'dotnet/core/extensions/httpclient-factory', NET)
microsoft('sql-model', 'sql/relational-databases/tables/primary-and-foreign-key-constraints?view=sql-server-ver16', SQL)
microsoft('normalization', 'office/troubleshoot/access/database-normalization-description', 'https://metanit.com/sql/tutorial/')
microsoft('sql-select', 'sql/t-sql/queries/select-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-null', 'sql/t-sql/language-elements/null-and-unknown-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-crud', 'sql/t-sql/statements/insert-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-update', 'sql/t-sql/queries/update-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-delete', 'sql/t-sql/statements/delete-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-joins', 'sql/relational-databases/performance/joins?view=sql-server-ver16', SQL)
microsoft('sql-group', 'sql/t-sql/queries/select-group-by-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-subqueries', 'sql/relational-databases/performance/subqueries?view=sql-server-ver16', SQL)
microsoft('sql-exists', 'sql/t-sql/language-elements/exists-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-cte', 'sql/t-sql/queries/with-common-table-expression-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-window', 'sql/t-sql/queries/select-over-clause-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-union', 'sql/t-sql/language-elements/set-operators-union-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-sort', 'sql/t-sql/queries/select-order-by-clause-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-views', 'sql/relational-databases/views/views?view=sql-server-ver16', SQL)
microsoft('sql-indexes', 'sql/relational-databases/sql-server-index-design-guide?view=sql-server-ver16', SQL)
microsoft('sql-plans', 'sql/relational-databases/performance/execution-plans?view=sql-server-ver16', SQL)
microsoft('sql-parameters', 'dotnet/framework/data/adonet/configuring-parameters-and-parameter-data-types', SQL)
microsoft('sql-transactions', 'sql/t-sql/language-elements/transactions-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-savepoints', 'sql/t-sql/language-elements/save-transaction-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-isolation', 'sql/t-sql/statements/set-transaction-isolation-level-transact-sql?view=sql-server-ver16', SQL)
microsoft('sql-locking', 'sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide?view=sql-server-ver16', SQL)
microsoft('sql-procedures', 'sql/relational-databases/stored-procedures/stored-procedures-database-engine?view=sql-server-ver16', SQL)
microsoft('sql-functions', 'sql/relational-databases/user-defined-functions/user-defined-functions?view=sql-server-ver16', SQL)
microsoft('sql-triggers', 'sql/relational-databases/triggers/dml-triggers?view=sql-server-ver16', SQL)
microsoft('sql-permissions', 'sql/relational-databases/security/permissions-database-engine?view=sql-server-ver16', SQL)
microsoft('tsql', 'sql/t-sql/language-reference?view=sql-server-ver16', 'https://metanit.com/sql/sqlserver/')
microsoft('sql-identity', 'sql/t-sql/statements/create-table-transact-sql-identity-property?view=sql-server-ver16')
microsoft('sql-sequence', 'sql/relational-databases/sequence-numbers/sequence-numbers?view=sql-server-ver16')
microsoft('sql-rowversion', 'sql/t-sql/data-types/rowversion-transact-sql?view=sql-server-ver16')
microsoft('sql-trycatch', 'sql/t-sql/language-elements/try-catch-transact-sql?view=sql-server-ver16')

for key, page in {
    'pg-mvcc': 'mvcc-intro', 'pg-isolation': 'transaction-iso', 'pg-locks': 'explicit-locking',
    'pg-upsert': 'sql-insert', 'pg-json': 'datatype-json', 'pg-indexes': 'indexes',
    'pg-explain': 'using-explain', 'pg-vacuum': 'routine-vacuuming', 'pg-wal': 'wal-intro',
    'pg-replication': 'warm-standby', 'pg-monitoring': 'monitoring-stats',
    'pg-backup': 'backup', 'pg-pooling': 'runtime-config-connection',
}.items():
    # PostgreSQL's permissive documentation licence includes its full notice.
    # The translation's own notice must be verified before importing it.
    reference(key, 'PostgreSQL / Postgres Professional',
              'https://www.postgresql.org/docs/16/' + page + '.html',
              'https://postgrespro.ru/docs/postgresql/16/' + page, SQL)

microsoft('sqlite', 'dotnet/standard/data/sqlite/', 'https://metanit.com/sql/sqlite/')
microsoft('sqlite-transactions', 'dotnet/standard/data/sqlite/transactions', 'https://metanit.com/sql/sqlite/')
microsoft('sqlite-errors', 'dotnet/standard/data/sqlite/database-errors', 'https://metanit.com/sql/sqlite/')
reference('mongodb', 'MongoDB / Metanit', 'https://www.mongodb.com/docs/manual/', 'https://metanit.com/nosql/mongodb/')
for key, path in {
    'ef-model': 'modeling/', 'ef-relations': 'modeling/relationships/', 'ef-cascade': 'saving/cascade-delete',
    'ef-migrations': 'managing-schemas/migrations/', 'ef-seeding': 'modeling/data-seeding',
    'ef-query': 'querying/client-eval', 'ef-loading': 'querying/related-data/',
    'ef-performance': 'performance/efficient-querying', 'ef-split': 'querying/single-split-queries',
    'ef-concurrency': 'saving/concurrency', 'ef-transactions': 'saving/transactions',
    'ef-sql': 'querying/sql-queries', 'ef-lifetime': 'dbcontext-configuration/',
}.items():
    microsoft(key, 'ef/core/' + path, EF)
microsoft('ado', 'dotnet/framework/data/adonet/ado-net-overview', 'https://metanit.com/sharp/adonet/')
microsoft('ado-pooling', 'dotnet/framework/data/adonet/sql-server-connection-pooling', 'https://metanit.com/sharp/adonet/')
reference('dapper', 'Dapper contributors', 'https://github.com/DapperLib/Dapper')
microsoft('networking', 'dotnet/fundamentals/networking/overview', NET)
microsoft('sockets', 'dotnet/fundamentals/networking/sockets/socket-services', NET)
microsoft('tls', 'dotnet/core/extensions/sslstream-best-practices', NET)
microsoft('proxy', 'aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0', ASP)
microsoft('http', 'dotnet/fundamentals/networking/http/httpclient', NET)
microsoft('rest', 'azure/architecture/best-practices/api-design', ASP)
microsoft('http-cache', 'aspnet/core/performance/caching/response?view=aspnetcore-10.0', ASP)
microsoft('openapi', 'aspnet/core/fundamentals/openapi/overview?view=aspnetcore-10.0', ASP)
microsoft('webhooks', 'azure/architecture/patterns/publisher-subscriber')
microsoft('websockets', 'aspnet/core/fundamentals/websockets?view=aspnetcore-10.0', NET)
microsoft('signalr', 'aspnet/core/signalr/introduction?view=aspnetcore-10.0', 'https://metanit.com/sharp/signalr/')
microsoft('signalr-groups', 'aspnet/core/signalr/groups?view=aspnetcore-10.0', 'https://metanit.com/sharp/signalr/')
microsoft('signalr-auth', 'aspnet/core/signalr/authn-and-authz?view=aspnetcore-10.0')
microsoft('grpc', 'aspnet/core/grpc/?view=aspnetcore-10.0', 'https://metanit.com/sharp/grpc/')
microsoft('grpc-stream', 'aspnet/core/grpc/services?view=aspnetcore-10.0', 'https://metanit.com/sharp/grpc/')
microsoft('grpc-deadline', 'aspnet/core/grpc/deadlines-cancellation?view=aspnetcore-10.0')
microsoft('grpc-version', 'aspnet/core/grpc/versioning?view=aspnetcore-10.0')
microsoft('auth', 'aspnet/core/security/authentication/?view=aspnetcore-10.0', ASP)
microsoft('authz', 'aspnet/core/security/authorization/introduction?view=aspnetcore-10.0', ASP)
microsoft('cookies', 'aspnet/core/security/authentication/cookie?view=aspnetcore-10.0', ASP)
microsoft('jwt', 'aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0', ASP)
microsoft('policies', 'aspnet/core/security/authorization/policies?view=aspnetcore-10.0', ASP)
microsoft('resource-auth', 'aspnet/core/security/authorization/resourcebased?view=aspnetcore-10.0', ASP)
microsoft('oidc', 'aspnet/core/security/authentication/configure-oidc-web-authentication?view=aspnetcore-10.0')
microsoft('csrf', 'aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0', ASP)
microsoft('cors', 'aspnet/core/security/cors?view=aspnetcore-10.0', ASP)
microsoft('secrets', 'aspnet/core/security/app-secrets?view=aspnetcore-10.0', ASP)
microsoft('protection', 'aspnet/core/security/data-protection/introduction?view=aspnetcore-10.0')
microsoft('passwords', 'aspnet/core/security/data-protection/consumer-apis/password-hashing?view=aspnetcore-10.0')
microsoft('logging-redaction', 'dotnet/core/extensions/data-redaction')
microsoft('messaging', 'dotnet/architecture/microservices/multi-container-microservice-net-applications/integration-event-based-microservice-communications')
microsoft('pubsub', 'azure/architecture/patterns/publisher-subscriber')
microsoft('competing', 'azure/architecture/patterns/competing-consumers')
microsoft('outbox', 'azure/architecture/databases/guide/transactional-outbox-cosmos')
microsoft('retry', 'azure/architecture/patterns/retry')
microsoft('saga', 'azure/architecture/patterns/saga')
reference('rabbitmq', 'RabbitMQ', 'https://www.rabbitmq.com/docs/confirms')
reference('rabbit-topology', 'RabbitMQ', 'https://www.rabbitmq.com/tutorials/amqp-concepts')
reference('rabbit-dlx', 'RabbitMQ', 'https://www.rabbitmq.com/docs/dlx')
reference('rabbit-ttl', 'RabbitMQ', 'https://www.rabbitmq.com/docs/ttl')
reference('kafka-topics', 'Yandex Cloud', 'https://yandex.cloud/en/docs/managed-kafka/concepts/topics', 'https://yandex.cloud/ru/docs/managed-kafka/concepts/topics')
reference('kafka-consumers', 'Yandex Cloud', 'https://yandex.cloud/en/docs/managed-kafka/concepts/producers-consumers', 'https://yandex.cloud/ru/docs/managed-kafka/concepts/producers-consumers')
reference('kafka-delivery', 'Apache Kafka', 'https://kafka.apache.org/40/design/design/')
microsoft('architecture', 'dotnet/architecture/modern-web-apps-azure/common-web-application-architectures')
microsoft('boundaries', 'dotnet/architecture/microservices/architect-microservice-container-applications/identify-microservice-domain-model-boundaries')
microsoft('domain-events', 'dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/domain-events-design-implementation')
microsoft('repository', 'dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design')
microsoft('cqrs', 'azure/architecture/patterns/cqrs')
microsoft('consistency', 'azure/architecture/guide/design-principles/minimize-coordination')
microsoft('circuit', 'azure/architecture/patterns/circuit-breaker')
microsoft('bulkhead', 'azure/architecture/patterns/bulkhead')
microsoft('locks', 'azure/architecture/patterns/leader-election')
microsoft('scaling', 'azure/architecture/best-practices/auto-scaling')
microsoft('cache', 'azure/architecture/patterns/cache-aside')
microsoft('memory-cache', 'aspnet/core/performance/caching/memory?view=aspnetcore-10.0', ASP)
microsoft('redis', 'aspnet/core/performance/caching/distributed?view=aspnetcore-10.0', ASP)
reference('redis-details', 'Redis', 'https://redis.io/docs/latest/develop/data-types/')
microsoft('docker', 'dotnet/architecture/microservices/container-docker-introduction/')
microsoft('docker-images', 'dotnet/architecture/microservices/container-docker-introduction/docker-containers-images-registries')
microsoft('docker-build', 'dotnet/core/docker/build-container?tabs=windows')
microsoft('docker-compose', 'dotnet/architecture/microservices/multi-container-microservice-net-applications/multi-container-applications-docker-compose')
reference('docker-details', 'Docker', 'https://docs.docker.com/reference/dockerfile/')

for key, path in {
    'k8s-components': 'concepts/overview/components/', 'k8s-namespaces': 'concepts/overview/working-with-objects/namespaces/',
    'k8s-labels': 'concepts/overview/working-with-objects/labels/', 'k8s-pods': 'concepts/workloads/pods/',
    'k8s-deploy': 'concepts/workloads/controllers/deployment/', 'k8s-replicas': 'concepts/workloads/controllers/replicaset/',
    'k8s-stateful': 'concepts/workloads/controllers/statefulset/', 'k8s-services': 'concepts/services-networking/service/',
    'k8s-ingress': 'concepts/services-networking/ingress/', 'k8s-config': 'concepts/configuration/configmap/',
    'k8s-secrets': 'concepts/configuration/secret/', 'k8s-dns': 'concepts/services-networking/dns-pod-service/',
    'k8s-probes': 'tasks/configure-pod-container/configure-liveness-readiness-startup-probes/',
    'k8s-resources': 'concepts/configuration/manage-resources-containers/', 'k8s-hpa': 'tasks/run-application/horizontal-pod-autoscale/',
    'k8s-volumes': 'concepts/storage/persistent-volumes/', 'k8s-jobs': 'concepts/workloads/controllers/job/',
    'k8s-cron': 'concepts/workloads/controllers/cron-jobs/', 'k8s-rbac': 'reference/access-authn-authz/rbac/',
    'k8s-accounts': 'concepts/security/service-accounts/',
}.items(): kubernetes(key, path)

microsoft('otel', 'dotnet/core/diagnostics/observability-with-otel')
microsoft('logging', 'dotnet/core/extensions/logging', ASP)
microsoft('metrics', 'dotnet/core/diagnostics/metrics')
microsoft('tracing', 'dotnet/core/diagnostics/distributed-tracing-concepts')
microsoft('profiling', 'dotnet/core/diagnostics/dotnet-counters')
microsoft('slo', 'azure/well-architected/reliability/metrics')
microsoft('load-testing', 'azure/well-architected/performance-efficiency/performance-test')
microsoft('testing', 'dotnet/core/testing/unit-testing-best-practices')
microsoft('integration-tests', 'aspnet/core/test/integration-tests?view=aspnetcore-10.0')
microsoft('db-tests', 'ef/core/testing/choosing-a-testing-strategy')
microsoft('time-tests', 'dotnet/standard/datetime/timeprovider-overview')
microsoft('faults', 'azure/well-architected/reliability/testing-strategy')
reference('git', 'Pro Git authors and translators', 'https://git-scm.com/book/en/v2', 'https://git-scm.com/book/ru/v2')
microsoft('cicd', 'azure/devops/pipelines/get-started/key-pipelines-concepts?view=azure-devops')
microsoft('pipeline-cache', 'azure/devops/pipelines/release/caching?view=azure-devops')
microsoft('pipeline-secrets', 'azure/devops/pipelines/process/set-secret-variables?view=azure-devops')
microsoft('pipeline-artifacts', 'azure/devops/pipelines/artifacts/pipeline-artifacts?view=azure-devops')
reference('github-actions', 'GitHub', 'https://docs.github.com/en/actions', 'https://docs.github.com/ru/actions')
reference('jenkins', 'Jenkins contributors', 'https://www.jenkins.io/doc/book/pipeline/')
