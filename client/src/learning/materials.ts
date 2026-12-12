import type { Block } from './contracts'

export type MaterialConceptInfo = { id: string; key: string; name: string; description: string }
export type ReadingState = { lastOpenedAt: string | null; isRead: boolean; isBookmarked: boolean; blockIndex: number; version: number }
export type ReadingCard = { id: string; blockCount?: number; materialId?: string; title: string; summary: string; locale: string; concepts: MaterialConceptInfo[]; reading: ReadingState; translationGroup?: string; deviceOnly?: boolean }
export type ReadingDetail = { material: ReadingCard; blocks: Block[] }
export type ReadingChange = { action: 'read' | 'bookmark' | 'position'; value?: boolean; blockIndex?: number }
export const readingStatus = (state: ReadingState, deviceOnly = false) => deviceOnly ? 'Downloaded material' : state.isRead ? 'Marked as read' : state.lastOpenedAt ? 'Reading started' : 'Not opened'
export const readingUrl = (material: ReadingCard, query?: URLSearchParams) => `/learn/materials/${material.id}${query?.size ? `?${query}` : ''}${!material.reading.isRead && material.reading.blockIndex > 0 ? `#reading-block-${material.reading.blockIndex}` : ''}`
