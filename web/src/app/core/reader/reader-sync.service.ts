import { DOCUMENT, DestroyRef, Injectable, effect, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import {
  LocalPositionRecord,
  READER_LOCAL_STORE,
  IReaderLocalStore,
} from './reader-local-store';
import { ReaderApiService } from './reader-api.service';
import {
  ActiveReadingIntervalInputDto,
  NewPositionCommand,
  PositionCommandDto,
  PositionDto,
} from './reader.models';
import { shouldAcceptServerPosition } from './reading-locator';

const DEVICE_KEY = 'memorial-reader-device';
const REVISION_KEY = 'memorial-reader-rev';
const PAGEHIDE_PREFIX = 'memorial-reader-pagehide-';

@Injectable({ providedIn: 'root' })
export class ReaderSyncService {
  private readonly store: IReaderLocalStore = inject(READER_LOCAL_STORE);
  private readonly api = inject(ReaderApiService);
  private readonly auth = inject(AuthService);
  private readonly document = inject(DOCUMENT);
  private memoryDeviceId: string | null = null;
  private memoryRevision = 0;
  private positionFlush: Promise<void> | null = null;
  private activityFlush: Promise<void> | null = null;
  private lastAccountId: string | null = null;

  constructor() {
    effect(() => {
      const accountId = this.auth.account()?.userId ?? null;
      if (accountId && accountId !== this.lastAccountId) {
        this.lastAccountId = accountId;
        queueMicrotask(() => void this.syncPendingForUser());
      } else if (!accountId) {
        this.lastAccountId = null;
      }
    });
    const window = this.document.defaultView;
    if (window) {
      const online = () => void this.syncPendingForUser();
      window.addEventListener('online', online);
      inject(DestroyRef).onDestroy(() => window.removeEventListener('online', online));
    }
  }

  get deviceId(): string {
    const stored = this.readStorage(DEVICE_KEY);
    if (stored) {
      return stored;
    }
    if (this.memoryDeviceId) {
      return this.memoryDeviceId;
    }
    const id = randomHex(16);
    this.memoryDeviceId = id;
    this.writeStorage(DEVICE_KEY, id);
    return id;
  }

  async saveLocalPosition(
    input: NewPositionCommand,
    titles: { workTitle?: string; partTitle?: string } = {},
  ): Promise<LocalPositionRecord> {
    const command: PositionCommandDto = {
      ...input,
      commandId: randomUuid(),
      deviceId: this.deviceId,
      clientRevision: this.nextRevision(),
      updatedAt: new Date().toISOString(),
    };
    const accountId = this.auth.account()?.userId ?? null;
    const record: LocalPositionRecord = {
      workId: command.workId,
      workPartId: command.workPartId,
      command,
      localSavedAt: Date.now(),
      dirtyToServer: true,
      ownerUserId: accountId,
      ...titles,
    };
    this.writeSessionBackup(record);
    await this.store.putPosition(record);
    if (accountId) {
      await this.store.enqueueOwnedCommand(command, accountId);
      void this.flushOutbox();
    }
    return record;
  }

  async getPositionForPart(workId: string, workPartId: string): Promise<LocalPositionRecord | null> {
    const stored = await this.store.getPartPosition(workId, workPartId);
    const backup = this.readSessionBackup(workId);
    if (
      backup?.workPartId === workPartId &&
      (!stored || backup.localSavedAt > stored.localSavedAt)
    ) {
      await this.store.putPosition(backup);
      return backup;
    }
    return stored;
  }

  async getLastPosition(workId: string): Promise<LocalPositionRecord | null> {
    const stored = await this.store.getLastPosition(workId);
    const backup = this.readSessionBackup(workId);
    if (backup && (!stored || backup.localSavedAt > stored.localSavedAt)) {
      await this.store.putPosition(backup);
      return backup;
    }
    return stored;
  }

  async flushOutbox(): Promise<void> {
    if (!this.auth.account()) {
      return;
    }
    if (this.positionFlush) {
      return this.positionFlush;
    }
    this.positionFlush = this.performPositionFlush();
    try {
      await this.positionFlush;
    } finally {
      this.positionFlush = null;
    }
  }

  async syncPendingForUser(): Promise<void> {
    const accountId = this.auth.account()?.userId ?? null;
    if (!accountId) {
      return;
    }
    const [positions, queued] = await Promise.all([
      this.store.getAllPositions(),
      this.store.getOutboxEntries(),
    ]);
    const queuedIds = new Set(queued.map((entry) => entry.command.commandId));
    for (const record of positions) {
      const belongsToCurrentUser = record.ownerUserId == null || record.ownerUserId === accountId;
      if (
        belongsToCurrentUser &&
        record.dirtyToServer &&
        !queuedIds.has(record.command.commandId)
      ) {
        await this.store.enqueueOwnedCommand(record.command, record.ownerUserId ?? null);
      }
    }
    await Promise.all([this.flushOutbox(), this.flushActivity()]);
  }

  async queueActivity(interval: ActiveReadingIntervalInputDto): Promise<void> {
    await this.store.enqueueActivity(interval);
    if (this.auth.account()) {
      void this.flushActivity();
    }
  }

  async flushActivity(): Promise<void> {
    if (!this.auth.account()) {
      return;
    }
    if (this.activityFlush) {
      return this.activityFlush;
    }
    this.activityFlush = this.performActivityFlush();
    try {
      await this.activityFlush;
    } finally {
      this.activityFlush = null;
    }
  }

  private async performPositionFlush(): Promise<void> {
    const accountId = this.auth.account()?.userId ?? null;
    if (!accountId) {
      return;
    }
    try {
      const queued = (await this.store.getOutboxEntries()).filter(
        (entry) => entry.ownerUserId == null || entry.ownerUserId === accountId,
      );
      for (let offset = 0; offset < queued.length; offset += 50) {
        if ((this.auth.account()?.userId ?? null) !== accountId) {
          return;
        }
        const batch = queued.slice(offset, offset + 50).map((entry) => entry.command);
        if (batch.length === 0) {
          continue;
        }
        const sentCommandIds = batch.map((command) => command.commandId);
        const response = await firstValueFrom(this.api.syncPositions(batch));
        for (const result of response.results) {
          const position = result.position;
          if (!position) {
            continue;
          }
          const local = await this.store.getPartPosition(position.workId, position.workPartId);
          if (shouldAcceptServerPosition(local?.command ?? null, position)) {
            const command = this.positionToCommand(position, local?.command.commandId);
            await this.store.putPosition({
              workId: position.workId,
              workPartId: position.workPartId,
              command,
              localSavedAt: Date.now(),
              dirtyToServer: false,
              workTitle: local?.workTitle,
              partTitle: local?.partTitle,
              ownerUserId: local?.ownerUserId ?? accountId,
            });
          }
        }
        await this.store.removeCommands(sentCommandIds);
        for (const command of batch) {
          const current = await this.store.getPartPosition(command.workId, command.workPartId);
          if (current?.command.commandId === command.commandId) {
            await this.store.putPosition({
              ...current,
              dirtyToServer: false,
              ownerUserId: current.ownerUserId ?? accountId,
            });
          }
        }
      }
    } catch {
      return;
    }
  }

  private async performActivityFlush(): Promise<void> {
    try {
      const pending = await this.store.getPendingActivity();
      for (let offset = 0; offset < pending.length; offset += 50) {
        const batch = pending.slice(offset, offset + 50);
        if (batch.length === 0) {
          continue;
        }
        await firstValueFrom(this.api.sendActivity(batch));
        await this.store.removeActivity(batch.map((interval) => interval.intervalId));
      }
    } catch {
      return;
    }
  }

  private positionToCommand(position: PositionDto, existingCommandId?: string): PositionCommandDto {
    const { serverUpdatedAt: _serverUpdatedAt, ...locator } = position;
    return { ...locator, commandId: existingCommandId ?? randomUuid() };
  }

  private nextRevision(): number {
    const stored = Number(this.readStorage(REVISION_KEY));
    const next = Math.max(this.memoryRevision, Number.isFinite(stored) ? stored : 0) + 1;
    this.memoryRevision = next;
    this.writeStorage(REVISION_KEY, String(next));
    return next;
  }

  private readStorage(key: string): string | null {
    try {
      return globalThis.localStorage?.getItem(key) ?? null;
    } catch {
      return null;
    }
  }

  private writeStorage(key: string, value: string): void {
    try {
      globalThis.localStorage?.setItem(key, value);
    } catch {
      return;
    }
  }

  private writeSessionBackup(record: LocalPositionRecord): void {
    try {
      globalThis.sessionStorage?.setItem(
        `${PAGEHIDE_PREFIX}${record.workId}`,
        JSON.stringify(record),
      );
    } catch {
      return;
    }
  }

  private readSessionBackup(workId: string): LocalPositionRecord | null {
    try {
      const raw = globalThis.sessionStorage?.getItem(`${PAGEHIDE_PREFIX}${workId}`);
      return raw ? (JSON.parse(raw) as LocalPositionRecord) : null;
    } catch {
      return null;
    }
  }
}

function randomHex(byteLength: number): string {
  const bytes = new Uint8Array(byteLength);
  try {
    if (!globalThis.crypto?.getRandomValues) {
      throw new Error('Secure random unavailable');
    }
    globalThis.crypto.getRandomValues(bytes);
  } catch {
    for (let index = 0; index < bytes.length; index += 1) {
      bytes[index] = Math.floor(Math.random() * 256);
    }
  }
  return [...bytes].map((value) => value.toString(16).padStart(2, '0')).join('');
}

function randomUuid(): string {
  try {
    const uuid = globalThis.crypto?.randomUUID();
    if (uuid) {
      return uuid;
    }
  } catch {
    // Use the byte-based fallback below.
  }
  const hex = randomHex(16).split('');
  hex[12] = '4';
  hex[16] = ((Number.parseInt(hex[16], 16) & 0x3) | 0x8).toString(16);
  const value = hex.join('');
  return `${value.slice(0, 8)}-${value.slice(8, 12)}-${value.slice(12, 16)}-${value.slice(16, 20)}-${value.slice(20)}`;
}
