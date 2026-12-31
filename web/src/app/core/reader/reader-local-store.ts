import { InjectionToken } from '@angular/core';
import { ActiveReadingIntervalInputDto, PositionCommandDto } from './reader.models';

export interface LocalPositionRecord {
  workId: string;
  workPartId: string;
  command: PositionCommandDto;
  localSavedAt: number;
  dirtyToServer: boolean;
  workTitle?: string;
  partTitle?: string;
  ownerUserId?: string | null;
}

export type StoredLocalPosition = LocalPositionRecord;
export type OutboxCommand = PositionCommandDto & { ownerUserId?: string | null };

export interface OutboxEntry {
  command: PositionCommandDto;
  ownerUserId: string | null;
}

export interface IReaderLocalStore {
  getPosition(workId: string): Promise<StoredLocalPosition | null>;
  getPartPosition(workId: string, workPartId: string): Promise<LocalPositionRecord | null>;
  putPosition(record: LocalPositionRecord): Promise<void>;
  getLastPosition(workId: string): Promise<LocalPositionRecord | null>;
  getAllPositions(): Promise<LocalPositionRecord[]>;
  enqueueCommand(command: PositionCommandDto): Promise<void>;
  enqueueOwnedCommand(command: PositionCommandDto, ownerUserId: string | null): Promise<void>;
  getOutboxCommands(): Promise<PositionCommandDto[]>;
  getOutboxEntries(): Promise<OutboxEntry[]>;
  removeCommands(commandIds: string[]): Promise<void>;
  countOutbox(): Promise<number>;
  enqueueActivity(interval: ActiveReadingIntervalInputDto): Promise<void>;
  getPendingActivity(): Promise<ActiveReadingIntervalInputDto[]>;
  removeActivity(intervalIds: string[]): Promise<void>;
  countPendingActivity(): Promise<number>;
}

function positionKey(workId: string, workPartId: string): string {
  return `${workId}:${workPartId}`;
}

function toOutboxEntry(stored: OutboxCommand): OutboxEntry {
  const { ownerUserId, ...command } = stored;
  return { command, ownerUserId: ownerUserId ?? null };
}

export class InMemoryReaderStore implements IReaderLocalStore {
  private readonly positions = new Map<string, LocalPositionRecord>();
  private readonly outbox = new Map<string, OutboxCommand>();
  private readonly activity = new Map<string, ActiveReadingIntervalInputDto>();

  getPosition(workId: string): Promise<StoredLocalPosition | null> {
    return this.getLastPosition(workId);
  }

  async getPartPosition(workId: string, workPartId: string): Promise<LocalPositionRecord | null> {
    return this.positions.get(positionKey(workId, workPartId)) ?? null;
  }

  async putPosition(record: LocalPositionRecord): Promise<void> {
    this.positions.set(positionKey(record.workId, record.workPartId), {
      ...record,
      command: { ...record.command },
    });
  }

  async getLastPosition(workId: string): Promise<LocalPositionRecord | null> {
    return (
      [...this.positions.values()]
        .filter((record) => record.workId === workId)
        .sort((a, b) => b.localSavedAt - a.localSavedAt)[0] ?? null
    );
  }

  async getAllPositions(): Promise<LocalPositionRecord[]> {
    return [...this.positions.values()].sort((a, b) => b.localSavedAt - a.localSavedAt);
  }

  async enqueueCommand(command: PositionCommandDto): Promise<void> {
    this.outbox.set(command.commandId, { ...command });
  }

  async enqueueOwnedCommand(
    command: PositionCommandDto,
    ownerUserId: string | null,
  ): Promise<void> {
    this.outbox.set(command.commandId, { ...command, ownerUserId });
  }

  async getOutboxCommands(): Promise<PositionCommandDto[]> {
    return [...this.outbox.values()].sort(
      (a, b) =>
        Date.parse(a.updatedAt) - Date.parse(b.updatedAt) || a.clientRevision - b.clientRevision,
    );
  }

  async getOutboxEntries(): Promise<OutboxEntry[]> {
    return [...this.outbox.values()]
      .sort(
        (a, b) =>
          Date.parse(a.updatedAt) - Date.parse(b.updatedAt) || a.clientRevision - b.clientRevision,
      )
      .map(toOutboxEntry);
  }

  async removeCommands(commandIds: string[]): Promise<void> {
    for (const commandId of commandIds) {
      this.outbox.delete(commandId);
    }
  }

  async countOutbox(): Promise<number> {
    return this.outbox.size;
  }

  async enqueueActivity(interval: ActiveReadingIntervalInputDto): Promise<void> {
    this.activity.set(interval.intervalId, { ...interval });
  }

  async getPendingActivity(): Promise<ActiveReadingIntervalInputDto[]> {
    return [...this.activity.values()].sort(
      (a, b) => Date.parse(a.startedAt) - Date.parse(b.startedAt),
    );
  }

  async removeActivity(intervalIds: string[]): Promise<void> {
    for (const intervalId of intervalIds) {
      this.activity.delete(intervalId);
    }
  }

  async countPendingActivity(): Promise<number> {
    return this.activity.size;
  }
}

const DATABASE_NAME = 'memorial-reader-v1';
const DATABASE_VERSION = 1;

export class IndexedDbReaderStore implements IReaderLocalStore {
  private readonly fallback = new InMemoryReaderStore();
  private databasePromise: Promise<IDBDatabase | null> | null = null;
  private warned = false;

  async getPosition(workId: string): Promise<StoredLocalPosition | null> {
    return this.getLastPosition(workId);
  }

  async getPartPosition(workId: string, workPartId: string): Promise<LocalPositionRecord | null> {
    const record = await this.execute<LocalPositionRecord | null>(
      'positions',
      'readonly',
      (store) => store.get([workId, workPartId]) as IDBRequest<LocalPositionRecord | null>,
      () => this.fallback.getPartPosition(workId, workPartId),
    );
    return record ?? null;
  }

  async putPosition(record: LocalPositionRecord): Promise<void> {
    await this.execute(
      'positions',
      'readwrite',
      (store) => store.put(record),
      () => this.fallback.putPosition(record),
    );
  }

  async getLastPosition(workId: string): Promise<LocalPositionRecord | null> {
    const records = await this.execute<LocalPositionRecord[]>(
      'positions',
      'readonly',
      (store) => store.index('by-work').getAll(workId) as IDBRequest<LocalPositionRecord[]>,
      async () => {
        const all = await this.fallback.getAllPositions();
        return all.filter((record) => record.workId === workId);
      },
    );
    return records.sort((a, b) => b.localSavedAt - a.localSavedAt)[0] ?? null;
  }

  async getAllPositions(): Promise<LocalPositionRecord[]> {
    const records = await this.execute<LocalPositionRecord[]>(
      'positions',
      'readonly',
      (store) => store.getAll() as IDBRequest<LocalPositionRecord[]>,
      () => this.fallback.getAllPositions(),
    );
    return records.sort((a, b) => b.localSavedAt - a.localSavedAt);
  }

  async enqueueCommand(command: PositionCommandDto): Promise<void> {
    await this.execute(
      'outbox',
      'readwrite',
      (store) => store.put(command),
      () => this.fallback.enqueueCommand(command),
    );
  }

  async enqueueOwnedCommand(
    command: PositionCommandDto,
    ownerUserId: string | null,
  ): Promise<void> {
    const stored: OutboxCommand = { ...command, ownerUserId };
    await this.execute(
      'outbox',
      'readwrite',
      (store) => store.put(stored),
      () => this.fallback.enqueueOwnedCommand(command, ownerUserId),
    );
  }

  async getOutboxCommands(): Promise<PositionCommandDto[]> {
    const commands = await this.execute<PositionCommandDto[]>(
      'outbox',
      'readonly',
      (store) => store.getAll() as IDBRequest<PositionCommandDto[]>,
      () => this.fallback.getOutboxCommands(),
    );
    return commands.sort(
      (a, b) =>
        Date.parse(a.updatedAt) - Date.parse(b.updatedAt) || a.clientRevision - b.clientRevision,
    );
  }

  async getOutboxEntries(): Promise<OutboxEntry[]> {
    const commands = await this.getOutboxCommands();
    return commands.map((command) => toOutboxEntry(command as OutboxCommand));
  }

  async removeCommands(commandIds: string[]): Promise<void> {
    await this.execute(
      'outbox',
      'readwrite',
      (store) => {
        for (const commandId of commandIds) {
          store.delete(commandId);
        }
      },
      () => this.fallback.removeCommands(commandIds),
    );
  }

  async countOutbox(): Promise<number> {
    return this.execute<number>(
      'outbox',
      'readonly',
      (store) => store.count(),
      () => this.fallback.countOutbox(),
    );
  }

  async enqueueActivity(interval: ActiveReadingIntervalInputDto): Promise<void> {
    await this.execute(
      'activity',
      'readwrite',
      (store) => store.put(interval),
      () => this.fallback.enqueueActivity(interval),
    );
  }

  async getPendingActivity(): Promise<ActiveReadingIntervalInputDto[]> {
    const intervals = await this.execute<ActiveReadingIntervalInputDto[]>(
      'activity',
      'readonly',
      (store) => store.getAll() as IDBRequest<ActiveReadingIntervalInputDto[]>,
      () => this.fallback.getPendingActivity(),
    );
    return intervals.sort((a, b) => Date.parse(a.startedAt) - Date.parse(b.startedAt));
  }

  async removeActivity(intervalIds: string[]): Promise<void> {
    await this.execute(
      'activity',
      'readwrite',
      (store) => {
        for (const intervalId of intervalIds) {
          store.delete(intervalId);
        }
      },
      () => this.fallback.removeActivity(intervalIds),
    );
  }

  async countPendingActivity(): Promise<number> {
    return this.execute<number>(
      'activity',
      'readonly',
      (store) => store.count(),
      () => this.fallback.countPendingActivity(),
    );
  }

  private openDatabase(): Promise<IDBDatabase | null> {
    this.databasePromise ??= new Promise<IDBDatabase | null>((resolve) => {
      try {
        const request = indexedDB.open(DATABASE_NAME, DATABASE_VERSION);
        request.onupgradeneeded = () => {
          const database = request.result;
          if (!database.objectStoreNames.contains('positions')) {
            const positions = database.createObjectStore('positions', {
              keyPath: ['workId', 'workPartId'],
            });
            positions.createIndex('by-work', 'workId', { unique: false });
          }
          if (!database.objectStoreNames.contains('outbox')) {
            database.createObjectStore('outbox', { keyPath: 'commandId' });
          }
          if (!database.objectStoreNames.contains('activity')) {
            database.createObjectStore('activity', { keyPath: 'intervalId' });
          }
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => {
          this.warnAboutFallback(request.error);
          resolve(null);
        };
        request.onblocked = () => {
          this.warnAboutFallback(new Error('IndexedDB open blocked'));
          resolve(null);
        };
      } catch (error) {
        this.warnAboutFallback(error);
        resolve(null);
      }
    });
    return this.databasePromise;
  }

  private warnAboutFallback(error: unknown): void {
    if (!this.warned) {
      this.warned = true;
      console.warn('IndexedDB недоступна; позиции чтения сохраняются только в памяти.', error);
    }
  }

  private async execute<T>(
    storeName: 'positions' | 'outbox' | 'activity',
    mode: IDBTransactionMode,
    operation: (store: IDBObjectStore) => IDBRequest | void,
    fallback: () => Promise<T>,
  ): Promise<T> {
    const database = await this.openDatabase();
    if (!database) {
      return fallback();
    }
    return new Promise<T>((resolve, reject) => {
      let result: T;
      const transaction = database.transaction(storeName, mode);
      transaction.oncomplete = () => resolve(result);
      transaction.onerror = () => reject(transaction.error);
      transaction.onabort = () => reject(transaction.error ?? new Error('IndexedDB transaction aborted'));
      const request = operation(transaction.objectStore(storeName));
      if (request) {
        request.onsuccess = () => {
          result = request.result as T;
        };
      }
    });
  }
}

export const READER_LOCAL_STORE = new InjectionToken<IReaderLocalStore>('READER_LOCAL_STORE', {
  providedIn: 'root',
  factory: () =>
    typeof indexedDB === 'undefined' ? new InMemoryReaderStore() : new IndexedDbReaderStore(),
});
