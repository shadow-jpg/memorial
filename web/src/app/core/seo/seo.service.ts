import { DOCUMENT, Injectable, REQUEST, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';

export interface SeoMetadata {
  title: string;
  description: string;
  canonicalUrl: string;
  robots: 'index, follow' | 'noindex, follow' | 'noindex, nofollow';
  ogType?: 'website' | 'article' | 'book' | 'profile';
  jsonLd?: Record<string, unknown>;
}

@Injectable({ providedIn: 'root' })
export class SeoService {
  private readonly document = inject(DOCUMENT);
  private readonly request = inject(REQUEST, { optional: true });
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private canonicalMetadataUrl: string | null = null;

  setMeta(metadata: SeoMetadata): void {
    this.canonicalMetadataUrl = metadata.canonicalUrl;
    const ogType = metadata.ogType ?? 'website';
    this.title.setTitle(`${metadata.title} — Memorial`);
    this.meta.updateTag({ name: 'description', content: metadata.description });
    this.meta.updateTag({ name: 'robots', content: metadata.robots });
    this.meta.updateTag({ property: 'og:title', content: metadata.title });
    this.meta.updateTag({ property: 'og:description', content: metadata.description });
    this.meta.updateTag({ property: 'og:type', content: ogType });
    this.meta.updateTag({ property: 'og:url', content: metadata.canonicalUrl });
    this.setCanonical(metadata.canonicalUrl);
    this.setJsonLd(metadata.jsonLd);
  }

  absoluteUrl(path: string): string {
    if (/^https?:\/\//i.test(path)) {
      return path;
    }
    const base = this.request?.url ?? this.document.location?.href ?? 'http://localhost:4200';
    return new URL(path, base).href;
  }

  hasMetadataFor(url: string): boolean {
    if (!this.canonicalMetadataUrl) {
      return false;
    }
    const canonical = new URL(this.canonicalMetadataUrl);
    const current = new URL(url, canonical);
    return current.origin === canonical.origin && current.pathname === canonical.pathname;
  }

  clearJsonLd(): void {
    this.document.head.querySelector('script[data-memorial-jsonld]')?.remove();
  }

  private setCanonical(url: string): void {
    let link = this.document.head.querySelector<HTMLLinkElement>('link[rel="canonical"]');
    if (!link) {
      link = this.document.createElement('link');
      link.setAttribute('rel', 'canonical');
      this.document.head.appendChild(link);
    }
    link.setAttribute('href', url);
  }

  private setJsonLd(data: Record<string, unknown> | undefined): void {
    let script = this.document.head.querySelector<HTMLScriptElement>(
      'script[data-memorial-jsonld]',
    );
    if (!data) {
      script?.remove();
      return;
    }
    if (!script) {
      script = this.document.createElement('script');
      script.type = 'application/ld+json';
      script.setAttribute('data-memorial-jsonld', '');
      this.document.head.appendChild(script);
    }
    script.textContent = JSON.stringify(data).replace(/</g, '\\u003c');
  }
}
