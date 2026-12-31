import {
  BlockTypeStr,
  StudioBlockDto,
  StudioPartDto,
  StudioWorkDto,
  WorkTypeStr,
} from './studio.models';

let fallbackBlockSequence = 0;

export function createEmptyBlock(type: BlockTypeStr): StudioBlockDto {
  return {
    blockId: createBlockId(),
    type,
    text: type === 'pageBreak' || type === 'image' ? null : '',
    level: type === 'heading' ? 2 : null,
    mediaAssetId: null,
    imageUrl: null,
    alt: null,
    caption: null,
    source: null,
    rights: null,
    width: null,
    height: null,
    isExternal: false,
  };
}

function createBlockId(): string {
  if (typeof globalThis.crypto !== 'undefined' && globalThis.crypto.randomUUID) {
    return globalThis.crypto.randomUUID();
  }
  fallbackBlockSequence += 1;
  const random = new Uint32Array(4);
  if (typeof globalThis.crypto !== 'undefined' && globalThis.crypto.getRandomValues) {
    globalThis.crypto.getRandomValues(random);
  } else {
    random.set([Date.now(), fallbackBlockSequence, Date.now() ^ fallbackBlockSequence, 0x6d656d6f]);
  }
  return Array.from(random, (value) => value.toString(16).padStart(8, '0')).join('');
}

export function makeBlockTextPreview(text: string | null, max = 80): string {
  if (!text) {
    return '';
  }
  const normalized = text.trim();
  return normalized.length <= max ? normalized : `${normalized.slice(0, Math.max(0, max - 1))}…`;
}

export function canHardDeleteSubmit(
  exactTitle: string,
  objectTitle: string,
  requiresPassword: boolean,
  password: string,
): boolean {
  return (
    exactTitle.length > 0 &&
    exactTitle === objectTitle &&
    (!requiresPassword || password.trim().length > 0)
  );
}

export function workStatusLabel(work: StudioWorkDto): string {
  if (work.deletedAt !== null) {
    return 'Убрана (скрыта — можно вернуть)';
  }
  if (work.isSubmittedForReview || work.submissionStatus === 'pendingReview') {
    return 'На модерации';
  }
  if (work.submissionStatus === 'rejected') {
    return work.publishedAt !== null ? 'Новая редакция отклонена' : 'Отклонена модерацией';
  }
  if (work.status === 'published' && work.moderationStatus === 'approved') {
    return 'Опубликована';
  }
  return 'Черновик';
}

export function partStatusLabel(part: StudioPartDto): string {
  if (part.deletedAt !== null) {
    return 'Убрана';
  }
  return part.currentPublishedVersionId === null ? 'Черновик' : 'Опубликована';
}

export function canUserDeleteInUi(
  roles: string[],
  work?: Pick<StudioWorkDto, 'isMemorial' | 'ownerUserId'>,
  currentUserId?: string | null,
): boolean {
  if (roles.includes('Admin')) {
    return true;
  }
  if (roles.includes('Moderator') || roles.includes('MemorialEditor')) {
    return false;
  }
  if (!work) {
    return true;
  }
  return !work.isMemorial && (!work.ownerUserId || work.ownerUserId === currentUserId);
}

export function workTypeLabel(type: WorkTypeStr): string {
  const labels: Record<WorkTypeStr, string> = {
    poem: 'Стихотворение',
    longPoem: 'Поэма',
    prose: 'Проза',
    collection: 'Сборник',
    book: 'Книга',
  };
  return labels[type];
}
