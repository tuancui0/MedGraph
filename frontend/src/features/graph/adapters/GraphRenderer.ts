import type { GraphViewModel } from '../model';

export type Highlight = {
  selectedId: string | null;
  /** When set, only these elements stand out. */
  path: { nodeIds: string[]; edgeIds: string[] } | null;
};

export type GraphRendererEvents = {
  /** A node was chosen, or the background (null). */
  select: (nodeId: string | null) => void;
  /** The user asked to load a node's neighbours. */
  expand: (nodeId: string) => void;
};

/**
 * MedGraph's own contract for drawing a graph. The rest of the application depends only on this, so the
 * underlying library can be replaced by writing another implementation.
 */
export interface GraphRenderer {
  mount(container: HTMLElement): void;
  /**
   * Shows exactly this graph. Nodes that were already shown keep their positions; new ones are placed near
   * `anchorId` when given.
   */
  setData(data: GraphViewModel, anchorId?: string | null): void;
  highlight(highlight: Highlight): void;
  zoomIn(): void;
  zoomOut(): void;
  fit(): void;
  focus(nodeId: string): void;
  /** Arranges every node afresh. */
  relayout(): void;
  resize(): void;
  on<E extends keyof GraphRendererEvents>(event: E, handler: GraphRendererEvents[E]): () => void;
  destroy(): void;
}

export type GraphRendererFactory = () => Promise<GraphRenderer>;
