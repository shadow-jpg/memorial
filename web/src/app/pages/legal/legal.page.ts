import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  EnvironmentInjector,
  computed,
  inject,
  runInInjectionContext,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { setHttpStatus } from '../../core/http-status';
import { SeoService } from '../../core/seo/seo.service';
import { legalDocuments } from './legal-content';

@Component({
  selector: 'app-legal-page',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './legal.page.html',
  styleUrl: './legal.page.css',
})
export class LegalPageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoService);
  private readonly injector = inject(EnvironmentInjector);
  protected readonly page = signal('');
  protected readonly document = computed(() => legalDocuments[this.page()] ?? null);

  constructor() {
    const destroyRef = inject(DestroyRef);
    this.route.paramMap.pipe(takeUntilDestroyed(destroyRef)).subscribe((params) => {
      this.page.set(params.get('page') ?? '');
      this.applyMetadata();
    });
  }

  private applyMetadata(): void {
    const page = this.page();
    const document = this.document();
    const canonicalUrl = this.seo.absoluteUrl(`/legal/${encodeURIComponent(page)}`);
    if (!document) {
      runInInjectionContext(this.injector, () => setHttpStatus(404));
      this.seo.setMeta({
        title: 'Страница правил не найдена',
        description: 'Запрошенный правовой документ не существует.',
        canonicalUrl,
        robots: 'noindex, nofollow',
      });
      return;
    }
    runInInjectionContext(this.injector, () => setHttpStatus(200));
    this.seo.setMeta({
      title: document.title,
      description: document.description,
      canonicalUrl,
      robots: 'index, follow',
    });
  }
}
