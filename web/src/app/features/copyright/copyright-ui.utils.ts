const caseStatuses: Record<string, string> = {
  received: 'Получено, принято к обработке',
  verificationPending: 'Ожидает проверки/подтверждения сведений',
  needsInformation: 'Нужны дополнительные сведения от заявителя',
  inReview: 'На рассмотрении специалиста',
  awaitingParty: 'Ожидает действия/ответа стороны',
  closed: 'Рассмотрение завершено',
};

const resolutions: Record<string, string> = {
  none: 'Решение по существу ещё не принято',
  rejected: 'В удовлетворении отказано',
  accessDisabled: 'Доступ к материалу отключён по решению',
  withdrawn: 'Жалоба отозвана заявителем',
  reinstated: 'Доступ восстановлен после пересмотра',
  courtOrderedHold: 'Удержание по судебному акту',
  otherLegalAction: 'Иной правовой порядок действий',
};

const targetActions: Record<string, string> = {
  none: 'Доступ не ограничен этим делом',
  temporarilyDisabled: 'Временно ограничен на время проверки',
  disabled: 'Отключён по правовой мере',
  reinstated: 'Восстановлен',
};

const counterNoticeStatuses: Record<string, string> = {
  submitted: 'Подано, ожидает проверки специалистом',
  needsInformation: 'Специалист запросил уточнение по возражению',
  forwarded: 'Передано заявителю',
  reinstatementScheduled: 'Восстановление запланировано и ожидает проверки условий',
  courtActionReported: 'Заявлено о судебном разбирательстве — автоматическое восстановление приостановлено',
  completed: 'Процедура завершена',
  rejected: 'Возражение отклонено специалистом',
};

const suggestedSteps: Record<string, string> = {
  none: 'Дополнительный шаг не рекомендуется',
  warning: 'Рекомендуется предупреждение после человеческой проверки',
  premoderation: 'Рекомендуется рассмотреть премодерацию после человеческой проверки',
  temporaryRestrictionReview: 'Рекомендуется человеческое рассмотрение временного ограничения',
  humanTerminationReview: 'Требуется отдельное человеческое рассмотрение прекращения обслуживания',
};

export function caseStatusLabel(status: string): string {
  return caseStatuses[status] ?? status;
}

export function resolutionLabel(status: string): string {
  return resolutions[status] ?? status;
}

export function targetActionLabel(status: string): string {
  return targetActions[status] ?? status;
}

export function counterNoticeStatusLabel(status: string): string {
  return counterNoticeStatuses[status] ?? status;
}

export function suggestedStepLabel(status: string): string {
  return suggestedSteps[status] ?? status;
}

export function isSafeHttpUrl(value: string): boolean {
  const url = value.trim();
  return url.startsWith('https://') || url.startsWith('http://');
}

export function extractCaseToken(input: string): string {
  const value = input.trim();
  if (!value.includes('accessToken=')) {
    return value;
  }
  try {
    return new URL(value, 'http://local').searchParams.get('accessToken')?.trim() || value;
  } catch {
    return value;
  }
}

export function newOperationKey(): string {
  if (typeof globalThis.crypto?.randomUUID === 'function') {
    return globalThis.crypto.randomUUID();
  }
  const bytes = new Uint8Array(16);
  if (typeof globalThis.crypto?.getRandomValues === 'function') {
    globalThis.crypto.getRandomValues(bytes);
  } else {
    for (let index = 0; index < bytes.length; index += 1) {
      bytes[index] = Math.floor(Math.random() * 256);
    }
  }
  return Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('');
}

export function apiErrorMessage(error: unknown, fallback: string): string {
  const candidate = error as { status?: number; error?: { detail?: unknown; title?: unknown } };
  if (typeof candidate?.error?.detail === 'string') return candidate.error.detail;
  if (typeof candidate?.error?.title === 'string') return candidate.error.title;
  if (candidate?.status === 0) return 'Нет соединения с сервером. Проверьте сеть и повторите попытку.';
  return fallback;
}

export function fileSizeLabel(size: number | null): string {
  if (size === null) return 'Размер не указан';
  if (size < 1024) return `${size} Б`;
  return `${(size / 1024).toFixed(1)} КБ`;
}
