import { t } from '../i18n'

export const specializations: Record<string, string> = {
  backend: 'Backend development', frontend: 'Frontend development', fullstack: 'Full-stack development',
  mobile: 'Mobile development', desktop: 'Desktop development', gamedev: 'Game development',
  embedded: 'Embedded development', 'data-engineering': 'Data engineering', 'data-science': 'Data science',
  ml: 'Machine learning', devops: 'DevOps', sre: 'Site reliability engineering', qa: 'Quality assurance',
  security: 'Application security', architecture: 'Software architecture', other: 'Other specialization',
}

export function specializationLabel(value: string) { return t(specializations[value] ?? value) }

