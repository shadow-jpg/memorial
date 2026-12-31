import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  AppealAcceptedResponse,
  AuthorMoratoriumDto,
  CreateMoratoriumRequest,
  ExtendMoratoriumRequest,
  ModerationAppealDto,
  ModerationMetricsDto,
  MoratoriumDto,
  StaffMemoryBookEntryDto,
  UserReputationDto,
} from './moderation.models';
import { UnsafeApiService } from './unsafe-api.service';

@Injectable({ providedIn: 'root' })
export class ModerationApiService {
  private readonly http = inject(HttpClient);
  private readonly unsafe = inject(UnsafeApiService);
  private readonly baseUrl = inject(API_BASE_URL);

  listMoratoriums(params: {
    activeOnly?: boolean;
    targetType?: string;
    targetId?: string;
  } = {}): Observable<MoratoriumDto[]> {
    let query = new HttpParams();
    if (params.activeOnly !== undefined) query = query.set('activeOnly', params.activeOnly);
    if (params.targetType?.trim()) query = query.set('targetType', params.targetType.trim());
    if (params.targetId?.trim()) query = query.set('targetId', params.targetId.trim());
    return this.http.get<MoratoriumDto[]>(this.url('/api/v1/moderation/moratoriums'), {
      params: query,
    });
  }

  getMyMoratoriums(): Observable<AuthorMoratoriumDto[]> {
    return this.http.get<AuthorMoratoriumDto[]>(this.url('/api/v1/moderation/moratoriums/mine'));
  }

  createMoratorium(request: CreateMoratoriumRequest, idempotencyKey?: string): Observable<MoratoriumDto> {
    const headers: Record<string, string> = idempotencyKey ? { 'Idempotency-Key': idempotencyKey } : {};
    return this.unsafe.send('POST', '/api/v1/moderation/moratoriums', request, headers);
  }

  liftMoratorium(id: string, reason: string): Observable<MoratoriumDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/moratoriums/${encodeURIComponent(id)}/lift`,
      { reason },
    );
  }

  extendMoratorium(id: string, request: ExtendMoratoriumRequest): Observable<MoratoriumDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/moratoriums/${encodeURIComponent(id)}/extend`,
      request,
    );
  }

  updateMoratoriumReason(
    id: string,
    request: { reasonCode: string; reasonText: string },
  ): Observable<MoratoriumDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/moratoriums/${encodeURIComponent(id)}/reason`,
      request,
    );
  }

  submitMoratoriumAppeal(moratoriumId: string, text: string): Observable<AppealAcceptedResponse> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/moratoriums/${encodeURIComponent(moratoriumId)}/appeal`,
      { text },
    );
  }

  listMoratoriumAppeals(status?: string): Observable<ModerationAppealDto[]> {
    const params = status?.trim() ? new HttpParams().set('status', status.trim()) : undefined;
    return this.http.get<ModerationAppealDto[]>(this.url('/api/v1/moderation/moratorium-appeals'), {
      params,
    });
  }

  resolveMoratoriumAppeal(
    appealId: string,
    body: { decision: 'accepted' | 'rejected'; note: string },
  ): Observable<ModerationAppealDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/moratorium-appeals/${encodeURIComponent(appealId)}/resolve`,
      body,
    );
  }

  listMemoryBookForStaff(status?: string): Observable<{ items: StaffMemoryBookEntryDto[] }> {
    const params = status?.trim() ? new HttpParams().set('status', status.trim()) : undefined;
    return this.http.get<{ items: StaffMemoryBookEntryDto[] }>(
      this.url('/api/v1/moderation/memory-book'),
      { params },
    );
  }

  approveMemoryBookEntry(id: string, note?: string): Observable<StaffMemoryBookEntryDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/memory-book/${encodeURIComponent(id)}/approve`,
      { note: note ?? null },
    );
  }

  rejectMemoryBookEntry(id: string, reason: string): Observable<StaffMemoryBookEntryDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/memory-book/${encodeURIComponent(id)}/reject`,
      { reason },
    );
  }

  returnMemoryBookEntryToPending(id: string): Observable<StaffMemoryBookEntryDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/moderation/memory-book/${encodeURIComponent(id)}/return-to-pending`,
      {},
    );
  }

  getModerationMetrics(): Observable<ModerationMetricsDto> {
    return this.http.get<ModerationMetricsDto>(this.url('/api/v1/moderation/metrics'));
  }

  getUserReputation(userId: string): Observable<UserReputationDto> {
    return this.http.get<UserReputationDto>(
      this.url(`/api/v1/moderation/reputation/${encodeURIComponent(userId)}`),
    );
  }

  private url(path: string): string {
    return apiUrl(path, this.baseUrl);
  }
}
