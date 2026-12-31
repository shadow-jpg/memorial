import { AccessModel, WorkType } from './public-api.models';

export function workTypeLabel(type: WorkType): string {
  const labels: Record<WorkType, string> = {
    poem: 'Стихотворение',
    longPoem: 'Поэма',
    prose: 'Проза',
    collection: 'Сборник',
    book: 'Книга',
  };
  return labels[type];
}

export function accessLabel(access: AccessModel, hasPublicText: boolean): string {
  if (access === 'metadataOnly') {
    return 'Библиографическая запись';
  }
  if (access === 'paid') {
    return 'Платное произведение';
  }
  return hasPublicText ? 'Открытый текст' : 'Свободный доступ';
}
