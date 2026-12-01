import { z } from 'zod';
import type { Reference, ReferenceRequest } from '../../api/types';
import { emptyToNull } from '../../lib/utils';

const optional = (max: number) => z.string().max(max, `Use at most ${max} characters.`);
const webAddress = optional(2000).refine((v) => !v.trim() || /^https?:\/\/\S+$/i.test(v.trim()), 'Use an http or https address.');

export const referenceSchema = z
  .object({
    type: z.enum(['Book', 'JournalArticle', 'Guideline', 'Website', 'Other']),
    title: z.string().trim().min(1, 'Enter the title.').max(500),
    authors: optional(5000),
    containerTitle: optional(500),
    publisher: optional(300),
    publicationYear: z.string().refine(
      (v) => !v.trim() || (/^\d{4}$/.test(v.trim()) && Number(v) >= 1400 && Number(v) <= new Date().getFullYear() + 1),
      'Enter a four-digit year.'),
    edition: optional(100),
    volume: optional(50),
    issue: optional(50),
    pages: optional(50),
    doi: optional(200).refine((v) => !v.trim() || /^10\.\d{4,9}\/\S+$/.test(v.trim()), 'A DOI looks like 10.1234/abc.'),
    isbn: optional(30),
    url: webAddress,
    accessedOn: z.string(),
    licenseName: optional(200),
    licenseUrl: webAddress,
    usageNotes: optional(2000),
    aiUse: z.enum(['Unknown', 'Permitted', 'Prohibited']),
  })
  .refine((v) => [v.doi, v.isbn, v.url, v.publisher].some((x) => x.trim()), {
    path: ['publisher'],
    message: 'Provide a publisher, DOI, ISBN or web address so the source can be traced.',
  });

export type ReferenceForm = z.infer<typeof referenceSchema>;

export function toReferenceForm(r?: Reference): ReferenceForm {
  return {
    type: r?.type ?? 'Book', title: r?.title ?? '', authors: r?.authors.join('\n') ?? '',
    containerTitle: r?.containerTitle ?? '', publisher: r?.publisher ?? '',
    publicationYear: r?.publicationYear?.toString() ?? '', edition: r?.edition ?? '', volume: r?.volume ?? '',
    issue: r?.issue ?? '', pages: r?.pages ?? '', doi: r?.doi ?? '', isbn: r?.isbn ?? '', url: r?.url ?? '',
    accessedOn: r?.accessedOn ?? '', licenseName: r?.licenseName ?? '', licenseUrl: r?.licenseUrl ?? '',
    usageNotes: r?.usageNotes ?? '', aiUse: r?.aiUse ?? 'Unknown',
  };
}

export function toReferenceBody(f: ReferenceForm): ReferenceRequest {
  return {
    type: f.type, title: f.title.trim(), authors: f.authors.split('\n').map((a) => a.trim()).filter(Boolean),
    containerTitle: emptyToNull(f.containerTitle), publisher: emptyToNull(f.publisher),
    publicationYear: f.publicationYear.trim() ? Number(f.publicationYear) : null,
    edition: emptyToNull(f.edition), volume: emptyToNull(f.volume), issue: emptyToNull(f.issue),
    pages: emptyToNull(f.pages), doi: emptyToNull(f.doi), isbn: emptyToNull(f.isbn), url: emptyToNull(f.url),
    accessedOn: emptyToNull(f.accessedOn), licenseName: emptyToNull(f.licenseName),
    licenseUrl: emptyToNull(f.licenseUrl), usageNotes: emptyToNull(f.usageNotes), aiUse: f.aiUse,
  };
}
