import { createElement, Fragment, type ReactNode } from 'react';
import type { Highlight } from '../../api/types';

/** ProseMirror JSON as stored by the API. */
export type RichNode = {
  type: string;
  attrs?: { blockId?: string; level?: number; start?: number; colspan?: number; rowspan?: number; href?: string };
  content?: RichNode[];
  text?: string;
  marks?: { type: string; attrs?: { href?: string } }[];
};

type Mark = Pick<Highlight, 'id' | 'startOffset' | 'endOffset' | 'color' | 'comment'>;

const markTags: Record<string, keyof React.JSX.IntrinsicElements> = {
  bold: 'strong', italic: 'em', underline: 'u', strike: 's', code: 'code', superscript: 'sup', subscript: 'sub',
};

const safeHref = (href: string | undefined) => (href && /^(https:|mailto:)/i.test(href) ? href : undefined);

/** Splits a text node at highlight boundaries. `offset` is the node's position within its block. */
function highlighted(text: string, offset: number, marks: Mark[]): ReactNode {
  const end = offset + text.length;
  const cuts = new Set([0, text.length]);
  for (const m of marks) {
    for (const edge of [m.startOffset, m.endOffset]) if (edge > offset && edge < end) cuts.add(edge - offset);
  }
  const points = [...cuts].sort((a, b) => a - b);
  return points.slice(0, -1).map((from, i) => {
    const piece = text.slice(from, points[i + 1]);
    const mark = marks.find((m) => m.startOffset <= offset + from && m.endOffset >= offset + points[i + 1]);
    return mark ? (
      <mark key={from} className={`mark-${mark.color}`} title={mark.comment ?? undefined} data-highlight={mark.id}>{piece}</mark>
    ) : (
      <Fragment key={from}>{piece}</Fragment>
    );
  });
}

function renderNodes(nodes: RichNode[] | undefined, byBlock: Map<string, Mark[]>, marks: Mark[], cursor: { at: number }): ReactNode {
  return nodes?.map((node, index) => <Fragment key={node.attrs?.blockId ?? index}>{renderNode(node, byBlock, marks, cursor)}</Fragment>);
}

/** Builds React elements from an allow-list; unknown nodes render only their children. No HTML is injected. */
function renderNode(node: RichNode, byBlock: Map<string, Mark[]>, marks: Mark[], cursor: { at: number }): ReactNode {
  if (node.type === 'text') {
    const text = node.text ?? '';
    let element: ReactNode = highlighted(text, cursor.at, marks);
    cursor.at += text.length;
    for (const mark of node.marks ?? []) {
      if (mark.type === 'link') {
        const href = safeHref(mark.attrs?.href);
        if (href) element = <a href={href} target="_blank" rel="noreferrer">{element}</a>;
      } else if (markTags[mark.type]) element = createElement(markTags[mark.type], null, element);
    }
    return element;
  }
  if (node.type === 'hardBreak') {
    cursor.at += 1;
    return <br />;
  }
  if (node.type === 'horizontalRule') return <hr className="border-line" />;

  // Offsets are counted within the nearest block that directly holds text.
  const holdsText = node.content?.some((c) => c.type === 'text');
  const blockId = node.attrs?.blockId;
  const ownMarks = holdsText && blockId ? (byBlock.get(blockId) ?? []) : marks;
  const children = renderNodes(node.content, byBlock, ownMarks, holdsText ? { at: 0 } : cursor);
  const attrs: Record<string, string> = holdsText && blockId ? { 'data-block-id': blockId } : {};

  switch (node.type) {
    case 'paragraph': return <p {...attrs}>{children}</p>;
    case 'heading': return createElement(`h${Math.min(4, Math.max(2, (node.attrs?.level ?? 2) + 1))}`, attrs, children);
    case 'bulletList': return <ul>{children}</ul>;
    case 'orderedList': return <ol start={node.attrs?.start}>{children}</ol>;
    case 'listItem': return <li {...attrs}>{children}</li>;
    case 'blockquote': return <blockquote>{children}</blockquote>;
    case 'codeBlock': return <pre {...attrs}><code>{children}</code></pre>;
    case 'table': return <div className="table-wrap"><table><tbody>{children}</tbody></table></div>;
    case 'tableRow': return <tr>{children}</tr>;
    case 'tableHeader': return <th colSpan={node.attrs?.colspan} rowSpan={node.attrs?.rowspan}>{children}</th>;
    case 'tableCell': return <td colSpan={node.attrs?.colspan} rowSpan={node.attrs?.rowspan}>{children}</td>;
    default: return children;
  }
}

export function RichText({ document, highlights = [], field }: { document: unknown; highlights?: Highlight[]; field?: string }) {
  const root = document as RichNode | null | undefined;
  if (!root?.content?.length) return null;
  const byBlock = new Map<string, Mark[]>();
  for (const h of highlights) {
    if (!h.isCurrentVersion || h.field !== field) continue;
    byBlock.set(h.blockId, [...(byBlock.get(h.blockId) ?? []), h]);
  }
  return (
    <div className="prose-lesson" data-field={field}>
      {renderNodes(root.content, byBlock, [], { at: 0 })}
    </div>
  );
}

export type TextSelection = { field: string; blockId: string; startOffset: number; endOffset: number; quotedText: string };

/** Describes the current selection if it lies within one block of lesson text. */
export function readSelection(selection: Selection | null): TextSelection | null {
  if (!selection || selection.isCollapsed || selection.rangeCount === 0) return null;
  const range = selection.getRangeAt(0);
  const elementOf = (node: Node) => (node instanceof Element ? node : node.parentElement);
  const block = elementOf(range.startContainer)?.closest('[data-block-id]');
  if (!block) return null;
  let quotedText = range.toString();
  if (block !== elementOf(range.endContainer)?.closest('[data-block-id]')) {
    // Selecting a whole paragraph often ends just outside it. Accept that if no further text is included.
    const inside = range.cloneRange();
    inside.setEnd(block, block.childNodes.length);
    if (inside.toString().trim() !== quotedText.trim()) return null;
    quotedText = inside.toString();
  }
  const field = block.closest('[data-field]')?.getAttribute('data-field');
  if (!field || !quotedText.trim() || quotedText.length > 2000) return null;

  const before = range.cloneRange();
  before.selectNodeContents(block);
  before.setEnd(range.startContainer, range.startOffset);
  // Line breaks are elements without text but count as one character, as in the renderer.
  const breaks = before.cloneContents().querySelectorAll('br').length;
  const startOffset = before.toString().length + breaks;
  return { field, blockId: block.getAttribute('data-block-id')!, startOffset, endOffset: startOffset + quotedText.length, quotedText };
}
