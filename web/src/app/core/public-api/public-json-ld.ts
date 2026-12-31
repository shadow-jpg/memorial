import { BreadcrumbDto, PartContentDto, WorkDetailDto } from './public-api.models';

export function breadcrumbJsonLd(crumbs: BreadcrumbDto[], origin: string): Record<string, unknown> {
  return {
    '@type': 'BreadcrumbList',
    itemListElement: crumbs.map((crumb, index) => ({
      '@type': 'ListItem',
      position: index + 1,
      name: crumb.name,
      item: new URL(crumb.path, origin).href,
    })),
  };
}

export function workJsonLd(detail: WorkDetailDto): Record<string, unknown> {
  const work = detail.work;
  const isBook = work.type === 'book' || work.type === 'collection';
  const schema: Record<string, unknown> = {
    '@type': isBook ? 'Book' : 'CreativeWork',
    name: work.title,
    url: detail.canonicalUrl,
    author: { '@type': 'Person', name: work.authorName },
    isAccessibleForFree: work.accessModel === 'free' && work.hasPublicText,
  };
  if (work.type === 'poem' || work.type === 'longPoem') {
    schema['genre'] = 'Poetry';
  }
  if (work.publicationYear !== null) {
    schema['datePublished'] = String(work.publicationYear);
  }
  if (work.isbn) {
    schema['isbn'] = work.isbn;
  }
  if (work.coverUrl) {
    schema['image'] = work.coverUrl;
  }
  return {
    '@context': 'https://schema.org',
    '@graph': [schema, breadcrumbJsonLd(detail.breadcrumb, detail.canonicalUrl)],
  };
}

export function partJsonLd(part: PartContentDto): Record<string, unknown> {
  const origin = new URL(part.canonicalUrl).origin;
  const workPath = `/works/${part.workSlug}`;
  return {
    '@context': 'https://schema.org',
    '@graph': [
      {
        '@type': 'CreativeWork',
        name: part.partTitle,
        url: part.canonicalUrl,
        author: { '@type': 'Person', name: part.authorName },
        isAccessibleForFree: true,
        isPartOf: {
          '@type': 'CreativeWork',
          name: part.workTitle,
          url: new URL(workPath, origin).href,
        },
      },
      breadcrumbJsonLd(
        [
          { name: 'Каталог', path: '/catalog' },
          { name: part.workTitle, path: workPath },
          { name: part.partTitle, path: part.canonicalPath },
        ],
        origin,
      ),
    ],
  };
}
