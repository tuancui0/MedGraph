import { Maximize, Minus, Plus, RotateCcw, Shuffle } from 'lucide-react';
import { useContext, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { ErrorState } from '../../components/ui';
import type { GraphRenderer, Highlight } from './adapters/GraphRenderer';
import type { GraphViewModel } from './model';
import { RendererContext } from './rendererContext';

export function GraphCanvas({ model, anchorId, highlight, onSelect, onExpand, onReset }: {
  model: GraphViewModel;
  anchorId: string | null;
  highlight: Highlight;
  onSelect: (id: string | null) => void;
  onExpand: (id: string) => void;
  onReset: () => void;
}) {
  const createRenderer = useContext(RendererContext);
  const container = useRef<HTMLDivElement>(null);
  const [renderer, setRenderer] = useState<GraphRenderer | null>(null);
  const [failure, setFailure] = useState<unknown>(null);
  const handlers = useRef({ onSelect, onExpand });
  useEffect(() => { handlers.current = { onSelect, onExpand }; });

  useEffect(() => {
    let alive = true;
    let created: GraphRenderer | null = null;
    let observer: ResizeObserver | undefined;
    createRenderer().then((instance) => {
      if (!alive || !container.current) return instance.destroy();
      created = instance;
      instance.mount(container.current);
      instance.on('select', (id) => handlers.current.onSelect(id));
      instance.on('expand', (id) => handlers.current.onExpand(id));
      if (typeof ResizeObserver !== 'undefined') {
        observer = new ResizeObserver(() => instance.resize());
        observer.observe(container.current);
      }
      setRenderer(instance);
    }).catch((error) => alive && setFailure(error));
    return () => {
      alive = false;
      observer?.disconnect();
      created?.destroy();
    };
  }, [createRenderer]);

  // The anchor only matters at the moment new data arrives.
  const anchor = useRef(anchorId);
  useEffect(() => { anchor.current = anchorId; });
  useEffect(() => { renderer?.setData(model, anchor.current); }, [renderer, model]);
  useEffect(() => { renderer?.highlight(highlight); }, [renderer, highlight, model]);

  function keys(event: KeyboardEvent) {
    if (event.target !== event.currentTarget) return;
    if (event.key === '+' || event.key === '=') renderer?.zoomIn();
    else if (event.key === '-') renderer?.zoomOut();
    else if (event.key === '0') renderer?.fit();
    else if (event.key === 'Escape') onSelect(null);
    else return;
    event.preventDefault();
  }

  const tools = [
    { label: 'Zoom in', icon: Plus, run: () => renderer?.zoomIn() },
    { label: 'Zoom out', icon: Minus, run: () => renderer?.zoomOut() },
    { label: 'Fit to view', icon: Maximize, run: () => renderer?.fit() },
    { label: 'Rearrange', icon: Shuffle, run: () => renderer?.relayout() },
    { label: 'Reset graph', icon: RotateCcw, run: onReset },
  ];

  if (failure) return <ErrorState error={failure} />;
  return (
    <div className="relative h-full min-h-96">
      {/* The library overrides the position of its container, so the container gets its size from this wrapper. */}
      <div className="absolute inset-0">
        <div ref={container} tabIndex={0} onKeyDown={keys} role="application" data-testid="graph-canvas"
          aria-label={`Knowledge graph with ${model.nodes.length} concepts. Plus and minus zoom, zero fits, Escape clears the selection. The list view offers the same information as text.`}
          className="h-full w-full touch-none" />
      </div>
      <div role="toolbar" aria-label="Graph controls" className="absolute bottom-3 left-3 flex gap-1 rounded-lg border border-line bg-white p-1 shadow-card">
        {tools.map((tool) => (
          <button key={tool.label} type="button" onClick={tool.run} aria-label={tool.label} title={tool.label}
            className="rounded-md p-2.5 text-navy hover:bg-canvas"><tool.icon className="size-4.5" /></button>
        ))}
      </div>
    </div>
  );
}
