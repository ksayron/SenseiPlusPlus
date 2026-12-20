import { useAccount } from '../auth/AccountContext'
import { t, useLocale } from '../i18n'
import { scenarioRequest, type ScenarioCard } from '../practice/scenarios'
import { useLoad } from './useLoad'
import { practiceForConcept } from './practiceBridge'

// Old hosts and offline reading still have the bundled chapter index.
export function usePracticeIndex() {
  const account = useAccount()
  const enabled = account.accountType !== 'Work'
  const locale = useLocale()
  const state = useLoad(async () => enabled && navigator.onLine ?
    scenarioRequest<ScenarioCard[]>('/scenarios?locale='+locale) : [], account.id+':'+locale+':'+enabled)
  const cards = Array.isArray(state.data) ? state.data : []
  function forConcept(key: string) {
    if (!enabled) return []
    const fallback = practiceForConcept(key)
    const matches = cards.filter(c=>c.conceptKey === key || c.key === fallback?.key)
    return matches.length ? matches : fallback ? [{...fallback,title:t(fallback.title)}] : []
  }
  return { enabled, cards, forConcept }
}
