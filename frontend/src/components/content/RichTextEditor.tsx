import { Extension } from '@tiptap/core';
import Subscript from '@tiptap/extension-subscript';
import Superscript from '@tiptap/extension-superscript';
import { TableKit } from '@tiptap/extension-table';
import { EditorContent, useEditor, useEditorState } from '@tiptap/react';
import StarterKit from '@tiptap/starter-kit';
import { Bold, Heading2, Heading3, Italic, Link2, List, ListOrdered, Quote, Redo2, Table, Underline, Undo2 } from 'lucide-react';
import { cx } from '../../lib/utils';

/** Keeps the server's block ids through editing, so that students' highlights stay attached. */
const BlockIds = Extension.create({
  name: 'blockIds',
  addGlobalAttributes() {
    return [{
      types: ['paragraph', 'heading', 'bulletList', 'orderedList', 'listItem', 'blockquote', 'codeBlock', 'table', 'tableRow', 'tableHeader', 'tableCell'],
      attributes: { blockId: { default: null, keepOnSplit: false } },
    }];
  },
});

const extensions = [
  StarterKit.configure({
    heading: { levels: [1, 2, 3] },
    link: { openOnClick: false, protocols: ['https', 'mailto'] },
  }),
  Subscript, Superscript, TableKit, BlockIds,
];

export default function RichTextEditor({ label, value, onChange, editable = true }: {
  label: string; value: unknown; onChange: (document: unknown) => void; editable?: boolean;
}) {
  const editor = useEditor({
    extensions,
    content: (value as object | null) ?? '',
    editable,
    editorProps: { attributes: { 'aria-label': label, role: 'textbox', 'aria-multiline': 'true' } },
    onUpdate: ({ editor }) => onChange(editor.getJSON()),
  });
  const active = useEditorState({
    editor,
    selector: ({ editor }) => ({
      bold: editor?.isActive('bold'), italic: editor?.isActive('italic'), underline: editor?.isActive('underline'),
      h2: editor?.isActive('heading', { level: 1 }), h3: editor?.isActive('heading', { level: 2 }),
      bullet: editor?.isActive('bulletList'), ordered: editor?.isActive('orderedList'),
      quote: editor?.isActive('blockquote'), link: editor?.isActive('link'),
    }),
  });
  if (!editor) return null;

  const chain = () => editor.chain().focus();
  const addLink = () => {
    if (editor.isActive('link')) return void chain().unsetLink().run();
    const href = window.prompt('Link address (https://…)')?.trim();
    if (href && /^(https:|mailto:)/i.test(href)) chain().setLink({ href }).run();
  };
  const tools = [
    { name: 'Heading', icon: Heading2, on: active?.h2, run: () => chain().toggleHeading({ level: 1 }).run() },
    { name: 'Subheading', icon: Heading3, on: active?.h3, run: () => chain().toggleHeading({ level: 2 }).run() },
    { name: 'Bold', icon: Bold, on: active?.bold, run: () => chain().toggleBold().run() },
    { name: 'Italic', icon: Italic, on: active?.italic, run: () => chain().toggleItalic().run() },
    { name: 'Underline', icon: Underline, on: active?.underline, run: () => chain().toggleUnderline().run() },
    { name: 'Bulleted list', icon: List, on: active?.bullet, run: () => chain().toggleBulletList().run() },
    { name: 'Numbered list', icon: ListOrdered, on: active?.ordered, run: () => chain().toggleOrderedList().run() },
    { name: 'Quote', icon: Quote, on: active?.quote, run: () => chain().toggleBlockquote().run() },
    { name: 'Link', icon: Link2, on: active?.link, run: addLink },
    { name: 'Insert table', icon: Table, run: () => chain().insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run() },
    { name: 'Undo', icon: Undo2, run: () => chain().undo().run() },
    { name: 'Redo', icon: Redo2, run: () => chain().redo().run() },
  ];

  return (
    <div>
      <p className="mb-1.5 text-sm font-medium text-navy">{label}</p>
      <div className="editor rounded-lg border border-line bg-white">
        {editable && (
          <div role="toolbar" aria-label={`${label} formatting`} className="flex flex-wrap gap-1 border-b border-line p-1.5">
            {tools.map((tool) => (
              <button key={tool.name} type="button" title={tool.name} aria-label={tool.name} aria-pressed={tool.on} onClick={tool.run}
                className={cx('rounded-md p-2 hover:bg-canvas', tool.on ? 'bg-navy/10 text-navy' : 'text-muted')}>
                <tool.icon className="size-4" />
              </button>
            ))}
          </div>
        )}
        <EditorContent editor={editor} className="prose-lesson max-w-none p-3" />
      </div>
    </div>
  );
}
