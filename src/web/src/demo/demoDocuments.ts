import type { DocumentFormat, DocumentText, MapDocument } from '../map/types';
import { me, sam } from './sampleMap';
import { ApiError } from '../api/httpApi';

const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60_000).toISOString();

function sample(id: string, title: string, change: Partial<MapDocument>): MapDocument {
  return {
    id,
    kind: 'File',
    format: 'Pdf',
    title,
    url: null,
    sizeBytes: 240_000,
    status: 'Ready',
    error: null,
    hasText: true,
    pageCount: null,
    isTruncated: false,
    addedBy: sam,
    addedAt: minutesAgo(40),
    readAt: minutesAgo(39),
    ...change,
  };
}

export const sampleDocuments: readonly DocumentText[] = [
  {
    document: sample('count', 'Cycle traffic count 2025.pdf', { pageCount: 14 }),
    passages: [
      {
        id: 'p1',
        page: 11,
        section: 'How we counted',
        text: '## How we counted\n\nTwo sensors in the road surface counted every bicycle in both directions, from the first of May until the end of June.',
      },
      {
        id: 'p2',
        page: 11,
        section: 'How we counted',
        text: 'Days with a broken sensor were left out. That happened three times.',
      },
      {
        id: 'p3',
        page: 12,
        section: 'The bridge',
        text: '## The bridge\n\nOn working days an average of 2,400 cyclists cross the bridge. Most of them pass before nine:\n\n| Time | Cyclists |\n|---|---|\n| 7–9 | 1,050 |\n| 9–16 | 520 |\n| 16–19 | 830 |',
      },
      {
        id: 'p4',
        page: 13,
        section: 'Weekends',
        text: '## Weekends\n\nAt weekends the number is lower, about 1,300 a day, but people stop more often.',
      },
    ],
  },
  {
    document: sample('permits', 'www.example.com/permits', {
      kind: 'Link',
      format: 'WebPage',
      url: 'https://www.example.com/permits',
      addedBy: me,
      addedAt: minutesAgo(20),
    }),
    passages: [
      {
        id: 'p1',
        page: null,
        section: 'Permits',
        text: '# Permits\n\nA kiosk needs a permit for the place and one for selling food. The council decides within eight weeks.',
      },
    ],
  },
  {
    document: sample('scan', 'Old drawings of the kiosk.pdf', {
      status: 'Failed',
      error: 'No text was found in this document.',
      hasText: false,
      readAt: null,
      addedAt: minutesAgo(10),
    }),
    passages: [],
  },
];

const formats: Readonly<Record<string, DocumentFormat>> = {
  pdf: 'Pdf',
  docx: 'Word',
  pptx: 'PowerPoint',
  md: 'Markdown',
  txt: 'Text',
};

/** The demo reads only plain text. For other files it makes something up. */
export async function demoFile(file: File): Promise<DocumentText> {
  const format = formats[file.name.split('.').at(-1)?.toLowerCase() ?? ''];
  if (!format) {
    throw new ApiError(400, 'This type of file cannot be used.');
  }
  const text =
    format === 'Markdown' || format === 'Text'
      ? await file.text()
      : 'The demo cannot read this file. In the real app its text would be here.';
  return added(
    { title: file.name, format, sizeBytes: file.size },
    text.split(/\n\s*\n/).filter((part) => part.trim()),
  );
}

export function demoLink(url: string): DocumentText {
  const { host, pathname } = new URL(url);
  return added(
    { title: `${host}${pathname.replace(/\/$/, '')}`, kind: 'Link', format: 'WebPage', url },
    ['The demo cannot visit this page. In the real app its text would be here.'],
  );
}

function added(
  details: Partial<MapDocument> & { readonly title: string },
  parts: readonly string[],
): DocumentText {
  return {
    document: sample(crypto.randomUUID(), details.title, {
      ...details,
      status: 'Processing',
      hasText: false,
      addedBy: me,
      addedAt: new Date().toISOString(),
      readAt: null,
    }),
    passages: parts.map((text, index) => ({
      id: `p${String(index + 1)}`,
      text,
      page: null,
      section: null,
    })),
  };
}
