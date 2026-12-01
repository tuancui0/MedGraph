import { createContext } from 'react';
import type { GraphRendererFactory } from './adapters/GraphRenderer';

/** Chooses the renderer. The graph library is downloaded only when a graph is first shown. */
export const RendererContext = createContext<GraphRendererFactory>(async () => {
  const { createCytoscapeRenderer } = await import('./adapters/cytoscapeRenderer');
  return createCytoscapeRenderer();
});
