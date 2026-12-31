import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  AppealAcceptedResponse,
} from './moderation.models';
import {
  CaseAppealStaffDto,
  CaseMessageDto,
  CasePartyViewDto,
  CopyrightCaseStaffDto,
  CopyrightCaseSummaryDto,
  CopyrightDeclarationDto,
  CounterNoticeDto,
  EvidenceItemDto,
  RepeatAssessmentDto,
  StaffCaseContactsDto,
  StaffRestrictionRequest,
  StaffWorkflowRequest,
  SubmitCopyrightCaseRequest,
  SubmitCopyrightCaseResponse,
  SubmitCounterNoticeRequest,
} from './copyright.models';
import { UnsafeApiService } from './unsafe-api.service';

@Injectable({ providedIn: 'root' })
export class CopyrightApiService {
  private readonly http = inject(HttpClient);
  private readonly unsafe = inject(UnsafeApiService);
  private readonly baseUrl = inject(API_BASE_URL);

  getDeclaration(): Observable<CopyrightDeclarationDto> {
    return this.http.get<CopyrightDeclarationDto>(
      this.url('/api/v1/public/copyright/declaration'),
    );
  }

  submitCase(
    request: SubmitCopyrightCaseRequest,
    idempotencyKey: string,
  ): Observable<SubmitCopyrightCaseResponse> {
    return this.unsafe.send('POST', '/api/v1/public/copyright/cases', request, {
      'Idempotency-Key': idempotencyKey,
    });
  }

  confirmCaseEmail(
    caseNumber: string,
    token: string,
  ): Observable<{ caseNumber: string; emailConfirmed: true }> {
    return this.unsafe.send(
      'POST',
      `${this.publicCasePath(caseNumber)}/confirm-email`,
      { token },
    );
  }

  getCaseView(caseNumber: string, accessToken?: string | null): Observable<CasePartyViewDto> {
    return this.http.get<CasePartyViewDto>(this.url(`${this.publicCasePath(caseNumber)}/view`), {
      headers: this.caseHeaders(accessToken),
      withCredentials: true,
    });
  }

  postCaseMessage(
    caseNumber: string,
    body: string,
    accessToken?: string | null,
  ): Observable<CaseMessageDto> {
    return this.unsafe.send('POST', `${this.publicCasePath(caseNumber)}/messages`, { body },
      this.caseHeaderRecord(accessToken));
  }

  submitCounterNotice(
    caseNumber: string,
    request: SubmitCounterNoticeRequest,
  ): Observable<CounterNoticeDto> {
    return this.unsafe.send('POST', `${this.publicCasePath(caseNumber)}/counter-notice`, request);
  }

  submitCaseAppeal(
    caseNumber: string,
    text: string,
    accessToken?: string | null,
  ): Observable<AppealAcceptedResponse> {
    return this.unsafe.send('POST', `${this.publicCasePath(caseNumber)}/appeals`, { text },
      this.caseHeaderRecord(accessToken));
  }

  uploadEvidence(
    caseNumber: string,
    file: File,
    accessToken?: string | null,
  ): Observable<EvidenceItemDto> {
    const body = new FormData();
    body.append('file', file, file.name);
    return this.unsafe.send('POST', `${this.publicCasePath(caseNumber)}/evidence`, body,
      this.caseHeaderRecord(accessToken));
  }

  downloadEvidence(evidenceId: string, caseAccessToken?: string | null): Observable<Blob> {
    return this.http.get(
      this.url(`/api/v1/copyright/evidence/${encodeURIComponent(evidenceId)}/download`),
      {
        responseType: 'blob',
        headers: this.caseHeaders(caseAccessToken),
        withCredentials: true,
      },
    );
  }

  listStaffCases(params: { status?: string; page?: number; pageSize?: number } = {}): Observable<{
    items: CopyrightCaseSummaryDto[];
    total: number;
    page: number;
    pageSize: number;
  }> {
    let query = new HttpParams();
    if (params.status?.trim()) query = query.set('status', params.status.trim());
    if (params.page !== undefined) query = query.set('page', params.page);
    if (params.pageSize !== undefined) query = query.set('pageSize', params.pageSize);
    return this.http.get<{
      items: CopyrightCaseSummaryDto[];
      total: number;
      page: number;
      pageSize: number;
    }>(this.url('/api/v1/copyright/cases'), { params: query });
  }

  getStaffCaseById(id: string): Observable<CopyrightCaseStaffDto> {
    return this.http.get<CopyrightCaseStaffDto>(
      this.url(`/api/v1/copyright/cases/${encodeURIComponent(id)}`),
    );
  }

  getStaffCaseByNumber(caseNumber: string): Observable<CopyrightCaseStaffDto> {
    return this.http.get<CopyrightCaseStaffDto>(
      this.url(`/api/v1/copyright/cases/by-number/${encodeURIComponent(caseNumber)}`),
    );
  }

  getStaffCaseContacts(id: string): Observable<StaffCaseContactsDto> {
    return this.http.get<StaffCaseContactsDto>(
      this.url(`/api/v1/copyright/cases/${encodeURIComponent(id)}/contacts`),
    );
  }

  staffWorkflow(
    caseId: string,
    request: StaffWorkflowRequest,
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'workflow'), request, key);
  }

  staffRestriction(
    caseId: string,
    request: StaffRestrictionRequest,
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'restriction'), request, key);
  }

  staffReviewCounterNotice(
    caseId: string,
    request: {
      expectedVersion: number;
      counterNoticeId: string;
      action: 'requestInfo' | 'forward' | 'reportCourtAction' | 'reject';
      note: string;
    },
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'counter-notice/review'), request, key);
  }

  staffAddCourtAction(
    caseId: string,
    request: { expectedVersion: number; reference: string; notes?: string | null },
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'court-action'), request, key);
  }

  staffClearCourtAction(
    caseId: string,
    request: { expectedVersion: number; reason: string },
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'court-action/clear'), request, key);
  }

  staffConfirmInfringement(
    caseId: string,
    request: { expectedVersion: number; reason: string; userId?: string | null },
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'confirm-infringement'), request, key);
  }

  staffFlagClaimantAbuse(
    caseId: string,
    request: { expectedVersion: number; flag: boolean; reason: string },
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(this.caseCommandPath(caseId, 'claimant-abuse-flag'), request, key);
  }

  staffResolveCaseAppeal(
    appealId: string,
    request: { expectedVersion: number; decision: 'accepted' | 'rejected'; note: string },
    key: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.staffCommand(
      `/api/v1/copyright/appeals/${encodeURIComponent(appealId)}/resolve`,
      request,
      key,
    );
  }

  staffListCaseAppeals(status?: string): Observable<CaseAppealStaffDto[]> {
    const params = status?.trim() ? new HttpParams().set('status', status.trim()) : undefined;
    return this.http.get<CaseAppealStaffDto[]>(this.url('/api/v1/copyright/appeals'), { params });
  }

  staffPostCaseMessage(caseId: string, body: string): Observable<CaseMessageDto> {
    return this.unsafe.send('POST', this.caseCommandPath(caseId, 'messages'), { body });
  }

  staffShareEvidence(evidenceId: string): Observable<EvidenceItemDto> {
    return this.unsafe.send(
      'POST',
      `/api/v1/copyright/evidence/${encodeURIComponent(evidenceId)}/share`,
      {},
    );
  }

  staffGetTargetSnapshot(caseTargetId: string): Observable<{ contentSnapshot: string }> {
    return this.http.get<{ contentSnapshot: string }>(
      this.url(`/api/v1/copyright/case-targets/${encodeURIComponent(caseTargetId)}/snapshot`),
    );
  }

  staffGetRepeatAssessment(userId: string): Observable<RepeatAssessmentDto> {
    return this.http.get<RepeatAssessmentDto>(
      this.url(`/api/v1/copyright/users/${encodeURIComponent(userId)}/repeat-assessment`),
    );
  }

  private staffCommand<TBody>(
    path: string,
    body: TBody,
    idempotencyKey: string,
  ): Observable<CopyrightCaseStaffDto> {
    return this.unsafe.send('POST', path, body, { 'Idempotency-Key': idempotencyKey });
  }

  private caseCommandPath(caseId: string, suffix: string): string {
    return `/api/v1/copyright/cases/${encodeURIComponent(caseId)}/${suffix}`;
  }

  private publicCasePath(caseNumber: string): string {
    return `/api/v1/public/copyright/cases/${encodeURIComponent(caseNumber)}`;
  }

  private caseHeaders(accessToken?: string | null): HttpHeaders {
    const token = accessToken?.trim();
    return token ? new HttpHeaders({ 'X-Case-Access-Token': token }) : new HttpHeaders();
  }

  private caseHeaderRecord(accessToken?: string | null): Record<string, string> {
    const token = accessToken?.trim();
    return token ? { 'X-Case-Access-Token': token } : {};
  }

  private url(path: string): string {
    return apiUrl(path, this.baseUrl);
  }
}
