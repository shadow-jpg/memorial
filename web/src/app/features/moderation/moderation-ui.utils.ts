const reasonLabels: Record<string, string> = {
  'rights-claim': 'Жалоба на авторские права',
  'illegal-content': 'Неприемлемое или незаконное содержимое',
  harassment: 'Домогательства или травля',
  spam: 'Спам',
  'personal-data': 'Персональные данные',
  'court-order': 'Судебный акт',
  'other-policy': 'Другое нарушение правил',
};

const historyLabels: Record<string, string> = {
  created: 'Наложен',
  extended: 'Продлён',
  reasonChanged: 'Изменена причина',
  lifted: 'Снят',
  expired: 'Истёк срок',
};

export function moratoriumReasonLabel(code: string): string {
  return reasonLabels[code] ?? code;
}

export function moratoriumStatusLabel(status: string): string {
  return status === 'active' ? 'Активен' : status === 'lifted' ? 'Снят' : 'Истёк';
}

export function moratoriumHistoryLabel(eventType: string): string {
  return historyLabels[eventType] ?? eventType;
}

export function memoryBookStatusLabel(status: string): string {
  return status === 'pending' ? 'Ожидает проверки' : status === 'approved' ? 'Одобрена' : 'Отклонена';
}

export function moderationApiError(error: unknown, fallback: string): string {
  const candidate = error as { status?: number; error?: { detail?: unknown; title?: unknown } };
  if (typeof candidate?.error?.detail === 'string') return candidate.error.detail;
  if (typeof candidate?.error?.title === 'string') return candidate.error.title;
  if (candidate?.status === 0) return 'Нет соединения с сервером. Повторите попытку после восстановления сети.';
  return fallback;
}
