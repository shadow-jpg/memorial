import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { Subject, of, throwError } from 'rxjs';
import { AccountDto } from '../auth/auth.models';
import { AuthService } from '../auth/auth.service';
import { InMemoryReaderStore, LocalPositionRecord, READER_LOCAL_STORE } from './reader-local-store';
import { ReaderApiService } from './reader-api.service';
import { ReaderSyncService } from './reader-sync.service';
import {
  ActiveReadingIntervalInputDto,
  NewPositionCommand,
  PositionCommandDto,
  PositionDto,
} from './reader.models';

const accountDto: AccountDto = {
  userId: 'user-1',
  email: 'reader@example.test',
  displayName: 'Reader',
  roles: [],
  emailConfirmed: true,
  twoFactorEnabled: false,
};

function input(part = 'p1'): NewPositionCommand {
  return {
    workId: 'w1',
    workPartId: part,
    workVersionId: 'v1',
    blockId: 'b1',
    characterOffset: 12,
    textPrefix: 'prefix',
    textSuffix: 'suffix',
    blockScrollRatio: 0,
    viewportWidth: 1280,
    viewportHeight: 800,
    readerSettingsHash: 'hash',
    overallProgress: 25,
  };
}

function fullCommand(id: string, updatedAt: string, revision = 1): PositionCommandDto {
  return {
    ...input(),
    commandId: id,
    deviceId: 'device-1',
    clientRevision: revision,
    updatedAt,
  };
}

function positionFrom(command: PositionCommandDto): PositionDto {
  const { commandId: _commandId, ...position } = command;
  return { ...position, serverUpdatedAt: command.updatedAt };
}

describe('ReaderSyncService', () => {
  let store: InMemoryReaderStore;
  let service: ReaderSyncService;
  let account: ReturnType<typeof signal<AccountDto | null>>;
  let syncPositions: ReturnType<typeof vi.fn>;
  let sendActivity: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    store = new InMemoryReaderStore();
    account = signal<AccountDto | null>(null);
    syncPositions = vi.fn(() => of({ results: [] }));
    sendActivity = vi.fn(() =>
      of({ acceptedCount: 1, rejectedCount: 0, duplicateCount: 0, acceptedSeconds: 20, totalActiveSeconds: 20 }),
    );
    TestBed.configureTestingModule({
      providers: [
        { provide: READER_LOCAL_STORE, useValue: store },
        {
          provide: AuthService,
          useValue: { account, sessionLoaded: signal(true), loadSession: vi.fn() },
        },
        { provide: ReaderApiService, useValue: { syncPositions, sendActivity } },
      ],
    });
    service = TestBed.inject(ReaderSyncService);
  });

  it('keeps a guest position local without calling the server', async () => {
    await service.saveLocalPosition(input(), { workTitle: 'Открытая книга' });
    expect((await store.getAllPositions())[0].workTitle).toBe('Открытая книга');
    expect(await store.countOutbox()).toBe(0);
    expect(syncPositions).not.toHaveBeenCalled();
  });

  it('uploads pending guest positions after login and clears acknowledged commands', async () => {
    await service.saveLocalPosition(input());
    account.set(accountDto);
    await service.syncPendingForUser();
    expect(syncPositions).toHaveBeenCalled();
    expect(syncPositions.mock.calls[0][0][0]).toMatchObject({ workId: 'w1', workPartId: 'p1' });
    expect(await store.countOutbox()).toBe(0);
    expect(await store.getPartPosition('w1', 'p1')).not.toBeNull();
  });

  it('retains a command offline and sends it when the network recovers', async () => {
    syncPositions.mockImplementation(() => throwError(() => new HttpErrorResponse({ status: 0 })));
    account.set(accountDto);
    await service.saveLocalPosition(input());
    await service.flushOutbox();
    expect(await store.countOutbox()).toBe(1);
    expect(await store.getPartPosition('w1', 'p1')).not.toBeNull();

    syncPositions.mockImplementation(() => of({ results: [] }));
    await service.flushOutbox();
    expect(await store.countOutbox()).toBe(0);
  });

  it('removes only the sent batch when a second command arrives during a pending request', async () => {
    const response = new Subject<{ results: [] }>();
    syncPositions.mockImplementation(() => response.asObservable());
    const first = fullCommand('command-1', '2026-12-31T10:00:00.000Z', 1);
    const second = fullCommand('command-2', '2026-12-31T10:00:01.000Z', 2);
    await store.enqueueCommand(first);
    account.set(accountDto);
    const flushing = service.flushOutbox();
    await Promise.resolve();
    await store.enqueueCommand(second);
    response.next({ results: [] });
    response.complete();
    await flushing;
    expect((await store.getOutboxCommands()).map((command) => command.commandId)).toEqual(['command-2']);
  });

  it('does not overwrite a fresh local position with an older sync response', async () => {
    const old = fullCommand('old-command', '2026-12-31T10:00:00.000Z', 1);
    const fresh = fullCommand('fresh-local', '2026-12-31T10:05:00.000Z', 5);
    const local: LocalPositionRecord = {
      workId: 'w1',
      workPartId: 'p1',
      command: fresh,
      localSavedAt: 100,
      dirtyToServer: true,
    };
    await store.putPosition(local);
    await store.enqueueCommand(old);
    syncPositions.mockImplementation(() =>
      of({ results: [{ commandId: old.commandId, workId: 'w1', applied: false, position: positionFrom(old) }] }),
    );
    account.set(accountDto);
    await service.flushOutbox();
    expect((await store.getPartPosition('w1', 'p1'))?.command.commandId).toBe('fresh-local');
  });

  it('does not send account A outbox commands after switching to account B', async () => {
    syncPositions.mockImplementation(() => throwError(() => new HttpErrorResponse({ status: 0 })));
    account.set(accountDto);
    await service.saveLocalPosition(input('a-part'));
    await service.flushOutbox();
    const commandA = (await store.getPartPosition('w1', 'a-part'))!.command.commandId;
    expect((await store.getOutboxEntries())[0]).toMatchObject({
      ownerUserId: accountDto.userId,
      command: { commandId: commandA },
    });

    const accountB = { ...accountDto, userId: 'user-b', email: 'b@example.test' };
    syncPositions.mockClear();
    syncPositions.mockImplementation(() => of({ results: [] }));
    account.set(accountB);
    await Promise.resolve();
    await service.saveLocalPosition(input('b-part'));
    await service.syncPendingForUser();

    const sentCommands = syncPositions.mock.calls.flatMap((call) => call[0] as PositionCommandDto[]);
    expect(sentCommands.some((command) => command.commandId === commandA)).toBe(false);
    expect(sentCommands.some((command) => command.workPartId === 'b-part')).toBe(true);
    const remaining = await store.getOutboxEntries();
    expect(remaining.some((entry) => entry.command.commandId === commandA)).toBe(true);
    expect(remaining.find((entry) => entry.command.commandId === commandA)?.ownerUserId).toBe(
      accountDto.userId,
    );
  });

  it('syncs guest positions after login but never moves account A positions to B', async () => {
    await service.saveLocalPosition(input('guest-part'));
    const guestCommand = (await store.getPartPosition('w1', 'guest-part'))!.command.commandId;
    syncPositions.mockImplementation(() => throwError(() => new HttpErrorResponse({ status: 0 })));
    account.set(accountDto);
    await service.syncPendingForUser();
    await service.saveLocalPosition(input('a-part'));
    await service.flushOutbox();
    const commandA = (await store.getPartPosition('w1', 'a-part'))!.command.commandId;

    const accountB = { ...accountDto, userId: 'user-b', email: 'b@example.test' };
    syncPositions.mockClear();
    syncPositions.mockImplementation(() => of({ results: [] }));
    account.set(accountB);
    await Promise.resolve();
    await service.syncPendingForUser();

    const sentCommands = syncPositions.mock.calls.flatMap((call) => call[0] as PositionCommandDto[]);
    expect(sentCommands.some((command) => command.commandId === guestCommand)).toBe(true);
    expect(sentCommands.some((command) => command.commandId === commandA)).toBe(false);
    expect((await store.getOutboxEntries()).map((entry) => entry.command.commandId)).toContain(
      commandA,
    );
  });

  it('serializes owned outbox commands without the client-only ownerUserId field', async () => {
    account.set(accountDto);
    await store.enqueueOwnedCommand(fullCommand('owned-command', '2026-12-31T10:00:00Z'), accountDto.userId);
    await service.flushOutbox();
    const sent = syncPositions.mock.calls[0][0][0] as PositionCommandDto;
    expect(sent).toMatchObject({
      commandId: 'owned-command',
      workId: 'w1',
      workPartId: 'p1',
      blockId: 'b1',
      deviceId: 'device-1',
    });
    expect('ownerUserId' in sent).toBe(false);
  });

  it('sends activity in idempotent batches and removes only acknowledged intervals', async () => {
    const interval: ActiveReadingIntervalInputDto = {
      intervalId: 'interval-1',
      workId: 'w1',
      workPartId: 'p1',
      startedAt: '2026-12-31T10:00:00.000Z',
      endedAt: '2026-12-31T10:01:00.000Z',
      activeSeconds: 60,
      wasVisible: true,
      hadInteraction: true,
    };
    await store.enqueueActivity(interval);
    account.set(accountDto);
    await service.flushActivity();
    expect(sendActivity).toHaveBeenCalledWith([interval]);
    expect(await store.countPendingActivity()).toBe(0);
  });
});
