import { describe, expect, it } from 'vitest'
import { changeFormat, newScenario } from './contracts'

describe('changing authored exercise formats', () => {
  it('preserves authored choices, explanations, and hints through flashcard conversion', () => {
    const authored = newScenario(1)
    authored.interaction.choices = [{ id: 'cancel', text: 'Pass the token' }, { id: 'ignore', text: 'Ignore cancellation' }]
    authored.evaluation.explanation = 'Cancellation is cooperative.'
    authored.hints = ['Inspect the arguments.']
    const flashcard = changeFormat(authored, 'Flashcard')
    expect(flashcard.evaluation.accepted).toEqual([])
    const ordering = changeFormat(flashcard, 'Ordering')
    expect(ordering.interaction.choices).toEqual(authored.interaction.choices)
    expect(ordering.evaluation.accepted).toEqual([{ selected: ['cancel', 'ignore'] }])
    expect(ordering.evaluation.explanation).toBe(authored.evaluation.explanation)
    expect(ordering.hints).toEqual(authored.hints)
    expect(authored.type).toBe('MultipleChoice')
  })
  it('converts mappings to a valid single-choice answer without carrying matching pairs', () => {
    const matching = newScenario(1, 'Matching')
    const prediction = changeFormat(matching, 'Prediction')
    expect(prediction.evaluation.accepted).toEqual([{ selected: ['a'] }])
    expect(prediction.interaction.multiple).toBe(false)
    expect(changeFormat(prediction, 'Prediction')).toBe(prediction)
  })
})
