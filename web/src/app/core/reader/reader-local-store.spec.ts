import { TestBed } from '@angular/core/testing';
import {
  InMemoryReaderStore,
  IndexedDbReaderStore,
  LocalPositionRecord,
  READER_LOCAL_STORE,
} from './reader-local-store';
import { ActiveReadingIntervalInputDto, PositionCommandDto } from './reader.models';

function command(id: string, part = 'p1', revision = 1): PositionCommandDto {
  return {
    commandId: id,
    workId: 'w1',
    workPartId: part,
    workVersionId: 'v1',
    blockId: 'b1',
    characterOffset: 4,
    textPrefix: 'abcd',
    textSuffix: 'efgh',
    blockScrollRatio: 0,
    viewportWidth: 320,
    viewportHeight: 700,
    readerSettingsHash: 'hash',
    deviceId: 'device',
    clientRevision: revision,
    updatedAt: `2026-12-31T12:00:0${revision}.000Z`,
    overallProgress: 20,
  };
}

function record(id: string, part: string, savedAt: number): LocalPositionRecord {
  const value = command(id, part);
  return { workId: 'w1', workPartId: part, command: value, localSavedAt: savedAt, dirtyToServer: true };
}

function activity(id: string): ActiveReadingIntervalInputDto {
  return {
    intervalId: id,
    workId: 'w1',
    workPartId: 'p1',
    startedAt: '2026-12-31T11:00:00.000Z',
    endedAt: '2026-12-31T11:01:00.000Z',
    activeSeconds: 60,
    wasVisible: true,
    hadInteraction: true,
  };
}

describe('reader local stores', () => {
  let store: InMemoryReaderStore;

  beforeEach(() => {
    store = new InMemoryReaderStore();
  });

  it('stores positions per work and part and replaces the same compound key', async () => {
    await store.putPosition(record('c1', 'p1', 1));
    await store.putPosition(record('c2', 'p1', 2));
    await store.putPosition(record('c3', 'p2', 3));
    expect((await store.getPartPosition('w1', 'p1'))?.command.commandId).toBe('c2');
    expect(await store.getAllPositions()).toHaveLength(2);
  });

  it('returns the most recently saved part as the last work position', async () => {
    await store.putPosition(record('c1', 'p1', 100));
    await store.putPosition(record('c2', 'p2', 300));
    await store.putPosition(record('c3', 'p3', 200));
    expect((await store.getLastPosition('w1'))?.workPartId).toBe('p2');
    expect((await store.getPosition('w1'))?.workPartId).toBe('p2');
  });

  it('sorts all local positions by recency for guest history', async () => {
    await store.putPosition(record('c1', 'p1', 100));
    await store.putPosition(record('c2', 'p2', 300));
    expect((await store.getAllPositions()).map((item) => item.command.commandId)).toEqual(['c2', 'c1']);
  });

  it('deduplicates outbox commands by commandId and sorts them for sync', async () => {
    await store.enqueueCommand(command('c2', 'p1', 2));
    await store.enqueueCommand(command('c1', 'p1', 1));
    await store.enqueueCommand({ ...command('c2', 'p1', 2), characterOffset: 99 });
    expect(await store.countOutbox()).toBe(2);
    expect((await store.getOutboxCommands()).map((item) => item.commandId)).toEqual(['c1', 'c2']);
    expect((await store.getOutboxCommands())[1].characterOffset).toBe(99);
  });

  it('keeps outbox ownership separate from the clean API command', async () => {
    await store.enqueueOwnedCommand(command('owned'), 'user-a');
    await store.enqueueCommand(command('legacy', 'p1', 2));
    const entries = await store.getOutboxEntries();
    expect(entries).toHaveLength(2);
    expect(entries.find((entry) => entry.command.commandId === 'owned')?.ownerUserId).toBe('user-a');
    expect(entries.find((entry) => entry.command.commandId === 'legacy')?.ownerUserId).toBeNull();
    expect(entries.every((entry) => !('ownerUserId' in entry.command))).toBe(true);
  });

  it('removes only explicitly acknowledged command ids', async () => {
    await store.enqueueCommand(command('c1'));
    await store.enqueueCommand(command('c2', 'p1', 2));
    await store.removeCommands(['c1']);
    expect((await store.getOutboxCommands()).map((item) => item.commandId)).toEqual(['c2']);
  });

  it('deduplicates and removes offline activity by intervalId', async () => {
    await store.enqueueActivity(activity('i1'));
    await store.enqueueActivity({ ...activity('i1'), activeSeconds: 45 });
    await store.enqueueActivity(activity('i2'));
    expect(await store.countPendingActivity()).toBe(2);
    expect((await store.getPendingActivity())[0].activeSeconds).toBe(45);
    await store.removeActivity(['i1']);
    expect((await store.getPendingActivity()).map((item) => item.intervalId)).toEqual(['i2']);
  });

  it('uses in-memory storage in the jsdom factory fallback', () => {
    TestBed.configureTestingModule({});
    expect(TestBed.inject(READER_LOCAL_STORE)).toBeInstanceOf(InMemoryReaderStore);
  });

  it('falls back without crashing when IndexedDB cannot be opened', async () => {
    const original = globalThis.indexedDB;
    const warning = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
    vi.stubGlobal('indexedDB', {
      open: () => {
        throw new Error('blocked');
      },
    });
    const indexedStore = new IndexedDbReaderStore();
    await indexedStore.putPosition(record('c1', 'p1', 1));
    expect((await indexedStore.getPartPosition('w1', 'p1'))?.command.commandId).toBe('c1');
    expect(warning).toHaveBeenCalledOnce();
    vi.stubGlobal('indexedDB', original);
  });
});
