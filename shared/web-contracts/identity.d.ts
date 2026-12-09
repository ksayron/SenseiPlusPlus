export interface Account { id: string; email: string; displayName: string; uiLocale: string; answerLanguage: string; timeZone: string; accountType?: 'Personal' | 'Work'; organizationId?: string | null }

export type Invitation = { id: string; organizationId: string; company: string; email: string; displayName: string; manager: boolean; state: string; expiresAt: string; deliveryState: string; localActivationUrl?: string | null; versionToken: string; requiresOwnerSignIn: boolean }
