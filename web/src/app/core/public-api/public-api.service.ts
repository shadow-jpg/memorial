import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { apiUrl } from '../config/api-config';
import {
  CatalogQuery,
  HomeResponse,
  MemorialResponse,
  PagedResult,
  PartContentDto,
  WorkDetailDto,
  WorkSummaryDto,
} from './public-api.models';

@Injectable({ providedIn: 'root' })
export class PublicApiService {
  private readonly http = inject(HttpClient);

  getHome(): Observable<HomeResponse> {
    return this.http.get<HomeResponse>(apiUrl('/api/v1/public/home'));
  }

  getMemorial(): Observable<MemorialResponse> {
    return this.http.get<MemorialResponse>(apiUrl('/api/v1/public/memorial'));
  }

  getCatalog(query: CatalogQuery): Observable<PagedResult<WorkSummaryDto>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== '') {
        params = params.set(key, String(value));
      }
    }
    return this.http.get<PagedResult<WorkSummaryDto>>(apiUrl('/api/v1/public/catalog'), { params });
  }

  getWork(slug: string): Observable<WorkDetailDto> {
    return this.http.get<WorkDetailDto>(apiUrl(`/api/v1/public/works/${encodeURIComponent(slug)}`));
  }

  getPart(slug: string, partSlug: string): Observable<PartContentDto> {
    return this.http.get<PartContentDto>(
      apiUrl(
        `/api/v1/public/works/${encodeURIComponent(slug)}/parts/${encodeURIComponent(partSlug)}`,
      ),
    );
  }
}
