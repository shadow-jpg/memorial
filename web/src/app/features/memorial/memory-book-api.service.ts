import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../../core/config/api-config';
import {
  MemoryBookSubmissionResponse,
  PublicMemoryBookEntryDto,
} from '../../core/moderation/moderation.models';
import { UnsafeApiService } from '../../core/moderation/unsafe-api.service';

@Injectable({ providedIn: 'root' })
export class MemoryBookApiService {
  private readonly http = inject(HttpClient);
  private readonly unsafe = inject(UnsafeApiService);
  private readonly baseUrl = inject(API_BASE_URL);

  getApproved(): Observable<{ items: PublicMemoryBookEntryDto[] }> {
    return this.http.get<{ items: PublicMemoryBookEntryDto[] }>(
      apiUrl('/api/v1/public/memorial/memory-book', this.baseUrl),
    );
  }

  submit(
    text: string,
    honeypotWebsite: string,
    idempotencyKey?: string,
  ): Observable<MemoryBookSubmissionResponse> {
    return this.unsafe.send('POST', '/api/v1/memorial/memory-book', {
      text,
      website: honeypotWebsite,
      idempotencyKey: idempotencyKey ?? null,
    });
  }
}
