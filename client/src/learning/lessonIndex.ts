import pins from './lessonPins.json'
// Keep the roadmap independent of the reader's question bank.
// Every listed localization has been checked against this exercise revision.
type Source = { key: string; revision: number; id: string }
export type LessonBinding = { revision: number; sources: Source[]; count: number }
const source = (key: string, id: string, revision = 1): Source => ({ key, id, revision })
export const bindings = {
  program: {
    revision: 2,
    count: 5,
    sources: [
      source('reading-csharp-01-01-program', '7f015519-f4ff-acdd-e303-2eda6ece3a2f', 2),
      source('reading-csharp-01-01-program-ru', 'db2aecfc-3b24-7e85-b1ff-6df5aa6d7fa2'),
    ],
  },
  joins: {
    revision: 3,
    count: 5,
    sources: [
      source('backend-reading-sql-joins-en', '3fc6487f-bb54-391c-492c-01eb5853df05'),
      source('backend-reading-sql-joins-ru', '18229a10-b76d-f796-a2f4-62c3d13eaf2a'),
    ],
  },
  secrets: {
    revision: 2,
    count: 5,
    sources: [
      source('backend-reading-secrets-en', 'fdcb3def-afd8-82c3-61ae-7c0d24f10ea7'),
      source('backend-reading-secrets-ru', 'b35c99c6-a5de-f1d7-aceb-3bd15b67f51d'),
    ],
  },
  rabbit: {
    revision: 2,
    count: 5,
    sources: [source('backend-reading-rabbitmq-en', '0eb3b4b2-608d-76a9-fcbb-7dca60ec8c46')],
  },
  retry: {
    revision: 3,
    count: 5,
    sources: [
      source('backend-reading-retry-en', 'f62bf3fa-9f97-f597-3a53-8d9f6d2f106d'),
      source('backend-reading-retry-ru', '8c3d3554-c5a4-6194-7a87-ceaf7ed28ed6'),
    ],
  },
  clients: {
    revision: 2,
    count: 5,
    sources: [
      source('backend-reading-http-clients-en', 'd2ce79ad-6cb9-8ffb-2ca8-812afcdb55d4'),
      source('backend-reading-http-clients-ru', '299c53d6-aae7-e904-16ca-4ce747d24050'),
    ],
  },
} satisfies Record<string, LessonBinding>

// Pin reviewed editions explicitly. New source revisions need a content check first.
export const additionalBindings: Record<string, LessonBinding> = Object.fromEntries(
  Object.entries(pins).map(([concept, sources]) => [concept, { sources, revision: 1, count: 5 }]),
)
const versions = new Map([...Object.values(bindings), ...Object.values(additionalBindings)].flatMap(set => set.sources.map(item => [item.id, set] as const)))
export const bindingFor = (materialVersionId: string) => versions.get(materialVersionId.toLowerCase())
