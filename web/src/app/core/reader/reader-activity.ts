import { ReaderSyncService } from './reader-sync.service';
import { ActiveReadingIntervalInputDto } from './reader.models';

const IDLE_LIMIT_MS = 90_000;
const MIN_INTERVAL_SECONDS = 15;
const MAX_INTERVAL_SECONDS = 1500;

export class ReaderActivityTracker {
  private startedAtMs: number | null = null;
  private lastInteractionAt = 0;
  private workId = '';
  private workPartId = '';
  private readonly timer: ReturnType<typeof setInterval>;
  private destroyed = false;

  constructor(
    private readonly document: Document,
    private readonly sync: ReaderSyncService,
  ) {
    this.timer = setInterval(() => this.tick(), 30_000);
  }

  noteInteraction(workId: string, workPartId: string, now = Date.now()): void {
    if (this.destroyed || this.document.visibilityState !== 'visible') {
      return;
    }
    this.lastInteractionAt = now;
    if (
      this.startedAtMs === null ||
      this.workId !== workId ||
      this.workPartId !== workPartId
    ) {
      this.closeCurrent(now, true);
      this.startedAtMs = now;
      this.workId = workId;
      this.workPartId = workPartId;
    }
  }

  closeCurrent(now = Date.now(), wasPreviouslyVisible = false): void {
    if (this.startedAtMs === null) {
      return;
    }
    const startedAtMs = this.startedAtMs;
    this.startedAtMs = null;
    if (this.destroyed || !this.workId || !this.workPartId) {
      return;
    }
    const visible = this.document.visibilityState === 'visible' || wasPreviouslyVisible;
    const recentlyActive = now - this.lastInteractionAt < IDLE_LIMIT_MS;
    if (!visible || !recentlyActive) {
      return;
    }
    const activeSeconds = Math.min(
      Math.floor((now - startedAtMs) / 1000),
      MAX_INTERVAL_SECONDS,
    );
    if (activeSeconds < MIN_INTERVAL_SECONDS) {
      return;
    }
    const interval: ActiveReadingIntervalInputDto = {
      intervalId: createIntervalId(),
      workId: this.workId,
      workPartId: this.workPartId,
      startedAt: new Date(startedAtMs).toISOString(),
      endedAt: new Date(now).toISOString(),
      activeSeconds,
      wasVisible: true,
      hadInteraction: true,
    };
    void this.sync.queueActivity(interval);
  }

  pagehide(): void {
    if (this.document.visibilityState === 'visible') {
      this.closeCurrent();
    } else {
      this.startedAtMs = null;
    }
  }

  destroy(): void {
    this.closeCurrent(Date.now(), true);
    this.destroyed = true;
    clearInterval(this.timer);
  }

  private tick(): void {
    if (this.destroyed || this.document.visibilityState !== 'visible') {
      return;
    }
    const now = Date.now();
    if (now - this.lastInteractionAt >= IDLE_LIMIT_MS) {
      this.closeCurrent(Math.min(now, this.lastInteractionAt + IDLE_LIMIT_MS), true);
      return;
    }
    const workId = this.workId;
    const workPartId = this.workPartId;
    this.closeCurrent(now, true);
    if (now - this.lastInteractionAt < IDLE_LIMIT_MS) {
      this.startedAtMs = now;
      this.workId = workId;
      this.workPartId = workPartId;
    }
  }
}

function createIntervalId(): string {
  try {
    const id = globalThis.crypto?.randomUUID();
    if (id) {
      return id;
    }
  } catch {
    // Fall through to a random UUID-shaped identifier.
  }
  const bytes = new Uint8Array(16);
  if (globalThis.crypto?.getRandomValues) {
    globalThis.crypto.getRandomValues(bytes);
  } else {
    for (let index = 0; index < bytes.length; index += 1) {
      bytes[index] = Math.floor(Math.random() * 256);
    }
  }
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = [...bytes].map((value) => value.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}
