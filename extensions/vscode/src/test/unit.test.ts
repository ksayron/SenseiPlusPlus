import { test } from 'node:test';
import assert from 'node:assert/strict';
import { groups, validNotes, State, Notes } from '../contracts';

test('grouping preserves older snapshots and excludes dismissed candidates', () => {
  const state = { repositories: [{ registration: { id: 'r' } }], candidates: [
    { id: 'old', repositoryId: 'r', kind: 'Unstaged', status: 'Pending', capturedAt: '2026-01-01' },
    { id: 'new', repositoryId: 'r', kind: 'Unstaged', status: 'Pending', capturedAt: '2026-01-02' },
    { id: 'dismissed', repositoryId: 'r', kind: 'Commit', status: 'Dismissed', capturedAt: '2026-01-03' },
    { id: 'other', repositoryId: 'other', kind: 'Unstaged', status: 'Pending', capturedAt: '2026-01-03' }
  ] } as unknown as State;
  const result = groups(state);
  assert.equal(result.length, 1);
  assert.deepEqual(result[0].snapshots.map(x => x.id), ['new', 'old']);
  assert.equal(state.candidates.length, 4);
});

test('webview notes reject unexpected properties, oversized fields and invalid concept IDs', () => {
  const notes: Notes = { title: '', context: '', role: '', actions: '', alternatives: '', outcome: '', uncertainty: '', assistance: '', conceptIds: [] };
  assert.equal(validNotes(notes), true);
  assert.equal(validNotes({ ...notes, source: 'hidden upload' }), false);
  assert.equal(validNotes({ ...notes, title: 'x'.repeat(241) }), false);
  assert.equal(validNotes({ ...notes, conceptIds: ['not-a-uuid'] }), false);
  assert.equal(validNotes({ ...notes, conceptIds: [null] }), false);
});
