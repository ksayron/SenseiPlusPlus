const byConcept = new Map([
  ['messaging-mechanisms-acknowledgements', { key: 'message-ack', title: 'Acknowledgements and redelivery' }],
  ['csharp-30-aspnet-03-02-lifetimes', { key: 'di-scope', title: 'Scoped dependency in a singleton' }],
  ['http-semantics-idempotency', { key: 'http-retry', title: 'Retry an HTTP request after timeout' }],
])

export function practiceForConcept(key: string) {
  return byConcept.get(key)
}

export function scenarioHref(scenario: NonNullable<ReturnType<typeof practiceForConcept>>, returnTo: string) {
  return '/practice/scenarios/' + scenario.key + '?' + new URLSearchParams({ returnTo })
}
