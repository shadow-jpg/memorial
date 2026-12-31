import { StudioWorkDto } from './studio.models';
import {
  canHardDeleteSubmit,
  canUserDeleteInUi,
  createEmptyBlock,
  makeBlockTextPreview,
  workStatusLabel,
} from './studio.utils';

function work(patch: Partial<StudioWorkDto>): StudioWorkDto {
  return {
    id: 'work-1',
    authorId: 'author-1',
    ownerUserId: 'user-1',
    title: 'Название',
    slug: 'nazvanie',
    type: 'poem',
    annotation: '',
    isbn: null,
    publicationYear: null,
    isCompleted: false,
    accessModel: 'free',
    restrictCopying: false,
    isMemorial: false,
    status: 'draft',
    moderationStatus: 'pending',
    submissionStatus: 'none',
    isSubmittedForReview: false,
    moderationRejectionReason: null,
    deletedAt: null,
    hasPublicText: false,
    rightsStatus: 'pending',
    publishedAt: null,
    updatedAt: '2026-12-31T10:00:00Z',
    createdAt: '2026-12-31T10:00:00Z',
    tags: [],
    coverUrl: null,
    coverAlt: null,
    sourceUrl: null,
    partCount: 0,
    ...patch,
  };
}

describe('studio utils', () => {
  it('creates stable unique non-empty block ids and complete defaults', () => {
    const first = createEmptyBlock('heading');
    const second = createEmptyBlock('text');
    expect(first.blockId).toBeTruthy();
    expect(second.blockId).toBeTruthy();
    expect(first.blockId).not.toBe(second.blockId);
    expect(first.level).toBe(2);
    expect(first).toMatchObject({
      text: '',
      mediaAssetId: null,
      imageUrl: null,
      isExternal: false,
    });
    expect(createEmptyBlock('pageBreak').text).toBeNull();
  });

  it('requires an ordinal exact title and a non-empty password when needed', () => {
    expect(canHardDeleteSubmit('', 'Книга', false, '')).toBe(false);
    expect(canHardDeleteSubmit('книга', 'Книга', false, '')).toBe(false);
    expect(canHardDeleteSubmit('Книга ', 'Книга', false, '')).toBe(false);
    expect(canHardDeleteSubmit('Книга', 'Книга', true, '')).toBe(false);
    expect(canHardDeleteSubmit('Книга', 'Книга', true, 'secret')).toBe(true);
    expect(canHardDeleteSubmit('Книга', 'Книга', false, '')).toBe(true);
  });

  it('distinguishes every main work status and a rejected new edition', () => {
    expect(workStatusLabel(work({}))).toBe('Черновик');
    expect(workStatusLabel(work({ isSubmittedForReview: true }))).toBe('На модерации');
    expect(workStatusLabel(work({ submissionStatus: 'rejected' }))).toBe('Отклонена модерацией');
    expect(workStatusLabel(work({ submissionStatus: 'rejected', publishedAt: '2026-01-01' }))).toBe(
      'Новая редакция отклонена',
    );
    expect(workStatusLabel(work({ status: 'published', moderationStatus: 'approved' }))).toBe(
      'Опубликована',
    );
    expect(workStatusLabel(work({ deletedAt: '2026-12-31' }))).toContain('можно вернуть');
  });

  it('never exposes deletion to moderators or memorial editors without admin', () => {
    expect(canUserDeleteInUi(['Moderator'], work({}), 'user-1')).toBe(false);
    expect(canUserDeleteInUi(['MemorialEditor'], work({}), 'user-1')).toBe(false);
    expect(canUserDeleteInUi(['Moderator', 'Admin'], work({}), 'user-1')).toBe(true);
    expect(canUserDeleteInUi(['User'], work({}), 'user-1')).toBe(true);
    expect(canUserDeleteInUi(['User'], work({ isMemorial: true }), 'user-1')).toBe(false);
    expect(canUserDeleteInUi(['User'], work({}), 'other-user')).toBe(false);
  });

  it('makes plain text previews without HTML interpretation', () => {
    expect(makeBlockTextPreview('  Короткий текст  ')).toBe('Короткий текст');
    expect(makeBlockTextPreview('а'.repeat(100), 80).length).toBe(80);
    expect(makeBlockTextPreview(null)).toBe('');
  });
});
