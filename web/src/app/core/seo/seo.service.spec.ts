import { TestBed } from '@angular/core/testing';
import { SeoService } from './seo.service';

describe('SeoService', () => {
  it('keeps one canonical and safely serializes JSON-LD without literal closing script tags', () => {
    const seo = TestBed.inject(SeoService);
    seo.setMeta({
      title: 'Первая страница', description: 'Описание', canonicalUrl: 'http://localhost/works/one',
      robots: 'index, follow', jsonLd: { '@context': 'https://schema.org', name: '</script><script>alert(1)</script>' },
    });
    seo.setMeta({
      title: 'Вторая страница', description: 'Новое описание', canonicalUrl: 'http://localhost/works/two',
      robots: 'noindex, nofollow', jsonLd: { '@context': 'https://schema.org', name: 'Новая работа' },
    });

    expect(document.head.querySelectorAll('link[rel="canonical"]')).toHaveLength(1);
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).toBe('http://localhost/works/two');
    expect(document.head.querySelectorAll('script[data-memorial-jsonld]')).toHaveLength(1);
    expect(document.head.querySelector('script[data-memorial-jsonld]')?.textContent).toContain('Новая работа');

    seo.setMeta({
      title: 'Опасное название', description: 'Описание', canonicalUrl: 'http://localhost/works/unsafe',
      robots: 'noindex, nofollow', jsonLd: { '@context': 'https://schema.org', name: '</script><script>alert(1)</script>' },
    });
    const script = document.head.querySelector('script[data-memorial-jsonld]');
    expect(script?.textContent).not.toContain('</script>');
    expect(script?.textContent).toContain('\\u003c/script>');
    expect(JSON.parse(script?.textContent ?? '{}').name).toBe('</script><script>alert(1)</script>');
  });
});
