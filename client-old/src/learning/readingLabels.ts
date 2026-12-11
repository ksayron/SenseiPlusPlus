import labels from './readingLabels.json'
import { getLocale } from '../i18n'

type NamedConcept = { key: string; name: string; description: string }
const catalogue: Record<string, { en: { name: string; description: string }; ru: { name: string; description: string } }> = labels

// Authored curriculum metadata, kept separate from interface translations.
// Unknown/user-created concepts retain their own names and descriptions.
export const conceptName = (concept: NamedConcept) => catalogue[concept.key]?.[getLocale()].name ?? concept.name
export const conceptDescription = (concept: NamedConcept) => catalogue[concept.key]?.[getLocale()].description ?? concept.description
export const conceptSearchText = (concept: NamedConcept) => [concept.key, concept.name, concept.description,
  ...Object.values(catalogue[concept.key] ?? {}).flatMap(value => [value.name, value.description])].join(' ').toLocaleLowerCase()
