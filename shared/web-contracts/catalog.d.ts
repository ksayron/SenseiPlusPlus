export type Difficulty = 'Beginner' | 'Intermediate' | 'Advanced'

export interface Concept {
  id: string
  key: string
  name: string
  description: string
  locale: string
  difficulty: Difficulty
  isActive: boolean
  createdAt: string
  versionToken: string
}
