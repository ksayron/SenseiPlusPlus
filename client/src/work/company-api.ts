import { request } from '../api'

export type Invitation = { id: string; organizationId: string; company: string; email: string; displayName: string; manager: boolean; state: string; expiresAt: string; deliveryState: string; localActivationUrl?: string | null; versionToken: string; requiresOwnerSignIn: boolean }
export type Company = { id: string; name: string; isManager: boolean; versionToken: string }
export type Project = { id: string; name: string; summary: string; role: 'Lead' | 'Developer' | 'Observer' | null; versionToken: string }
export type Employee = { id: string; displayName: string; email: string }
export const roleLabels = { Lead: 'Project lead', Developer: 'Developer', Observer: 'Observer' }
export const companySend = <T,>(path: string, body: unknown, version?: string, method = 'POST') => request<T>(path, { method, ...(body === undefined ? {} : { body: JSON.stringify(body) }), headers: version ? { 'If-Match': `"${version}"` } : undefined }, true)
export const formValues = (form: HTMLFormElement) => Object.fromEntries(new FormData(form).entries())
