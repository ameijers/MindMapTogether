import { makeStyles, tokens } from '@fluentui/react-components';
import {
  Background,
  ConnectionMode,
  getViewportForBounds,
  MiniMap,
  ReactFlow,
  useReactFlow,
  type NodeChangeset,
  type NodeMouseHandler,
  type OnNodeDrag,
} from '@xyflow/react';
import '@xyflow/react/dist/base.css';
import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState } from 'react';
import { suggestionClass, takePicture } from '../export/mapImage';
import type { Size } from '../map/layout';
import { stateAt } from '../history/timeline';
import { layoutMap } from '../map/layoutMap';
import { canLink, canMove, predict } from '../map/rules';
import { acceptedOnly, findNode } from '../map/state';
import { useCanEdit, useChat, useLive, useMapState, useRoom, useUi } from '../room/RoomContext';
import { isPresenting } from '../room/uiStore';
import { findMatches } from '../search/search';
import { strings } from '../strings';
import { usePrefersReducedMotion } from '../theme/useSystemTheme';
import { boundsOf, edgesOf, framesOf, nodeAt, withDragged } from './canvasItems';
import { CanvasNode, type CanvasNodeType } from './CanvasNode';
import { GroupFrame, type FrameNodeType } from './GroupFrame';
import { BranchEdge, LinkEdge, type BranchEdgeType, type LinkEdgeType } from './edges';
import { handleKey } from './keys';
import { NodeMenu } from './NodeMenu';
import { describeNodes } from './nodeData';
import { nodeLook } from './nodeLook';
import { useGlide } from './useGlide';
import { ZoomControls } from './ZoomControls';

const useStyles = makeStyles({
  canvas: {
    position: 'absolute',
    inset: 0,
    outlineStyle: 'none',
    backgroundColor: tokens.colorNeutralBackground2,
    ':focus-visible': {
      outline: `${tokens.strokeWidthThin} solid ${tokens.colorBrandStroke1}`,
      outlineOffset: '-1px',
    },
    '--xy-connectionline-stroke': tokens.colorBrandStroke1,
    '--xy-connectionline-stroke-width': '2',
    '--xy-minimap-background-color': tokens.colorNeutralBackground1,
    '--xy-minimap-mask-background-color': `color-mix(in srgb, ${tokens.colorNeutralBackground3} 65%, transparent)`,
    '--xy-attribution-background-color': 'transparent',
  },
  minimap: {
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
    overflow: 'hidden',
    '@container (max-width: 560px)': { display: 'none' },
  },
  hidden: {
    position: 'absolute',
    width: '1px',
    height: '1px',
    overflow: 'hidden',
    clipPath: 'inset(50%)',
    whiteSpace: 'nowrap',
  },
});

type FlowNode = CanvasNodeType | FrameNodeType;

const nodeTypes = { map: CanvasNode, frame: GroupFrame };
const nothingFolded: ReadonlySet<string> = new Set();
const edgeTypes = { branch: BranchEdge, link: LinkEdge };
const zoomRange = { min: 0.2, max: 2 } as const;
// Tells Fluent's focus management that the canvas uses Tab itself.
const ownTabKey = JSON.stringify({ focusable: { ignoreKeydown: { Tab: true } } });

export function MapCanvas() {
  const styles = useStyles();
  const room = useRoom();
  const { actions, me, ui } = room;
  const canEdit = useCanEdit();
  const prefersReducedMotion = usePrefersReducedMotion();
  const flow = useReactFlow<CanvasNodeType, BranchEdgeType | LinkEdgeType>();
  const container = useRef<HTMLDivElement>(null);

  const view = useMapState();
  const messages = useChat((chat) => chat.messages);
  const draft = useUi((state) => state.draft);
  const folded = useUi((state) => state.collapsed);
  const focusId = useUi((state) => state.focusId);
  const filters = useUi((state) => state.filters);
  const dragged = useUi((state) => state.dragged);
  const fitRequest = useUi((state) => state.fitRequest);
  const selectedNodeId = useUi((state) => state.selectedNodeId);
  const isTyping = useUi((state) => state.draft !== null || state.editingNodeId !== null);
  const search = useUi((state) => state.search);
  const branchColors = useUi((state) => state.branchColors);
  const presenting = useUi(isPresenting);
  const kind = useLive((live) => live.settings.layout ?? 'Balanced');
  // A presentation shows every branch, whatever is folded on this screen.
  const collapsed = presenting ? nothingFolded : folded;

  const playback = useUi((ui) => ui.playback);
  const timeline = playback?.timeline ?? null;
  const replayedVersion = playback?.version ?? 0;
  const replayed = useMemo(
    () => (timeline ? stateAt(timeline, replayedVersion) : null),
    [timeline, replayedVersion],
  );
  const state = useMemo(() => {
    if (replayed) {
      return replayed;
    }
    if (presenting) {
      return acceptedOnly(view);
    }
    return draft
      ? predict(view, { kind: 'AddNode', ...draft, label: strings.canvas.newNodePlaceholder }, me)
      : view;
  }, [view, draft, me, presenting, replayed]);
  const found = useMemo(
    () => new Set(search ? findMatches(state, search.query) : []),
    [state, search],
  );

  const [sizes, setSizes] = useState<ReadonlyMap<string, Size>>(new Map());
  const layout = useMemo(
    () => layoutMap(state, { sizes, collapsed, focusId, layout: kind }),
    [state, sizes, collapsed, focusId, kind],
  );
  const target = useMemo(() => withDragged(layout, dragged), [layout, dragged]);
  const shown = useGlide(target, dragged !== null || prefersReducedMotion);

  const data = useMemo(
    () =>
      describeNodes(state, layout, collapsed, filters, messages, {
        selectedId: presenting ? null : selectedNodeId,
        matches: found,
        branchColors,
      }),
    [state, layout, collapsed, filters, messages, presenting, selectedNodeId, found, branchColors],
  );
  const nodes = useMemo(() => {
    const result: FlowNode[] = [];
    // Behind the nodes and lines, in the order of the tree, so that a group in a group is on top.
    for (const { x, y, id, ...frame } of framesOf(state, shown, data, kind)) {
      result.push({
        id: `frame-${id}`,
        type: 'frame',
        position: { x, y },
        data: frame,
        width: frame.width,
        height: frame.height,
        draggable: false,
        selectable: false,
        zIndex: -1,
        style: { pointerEvents: 'none' },
      });
    }
    for (const { id, x, y, width, height } of shown.values()) {
      const item = data.get(id);
      if (item) {
        const measured = sizes.get(id);
        result.push({
          id,
          type: 'map',
          position: { x, y },
          data: item,
          draggable: canEdit && !item.isRoot,
          // Suggestions and a node that is still being written stay out of an image of the map.
          ...((item.node.status === 'Proposed' || draft?.nodeId === id) && {
            className: suggestionClass,
          }),
          // Without a size a node is hidden at first, and then its text box cannot get the focus.
          ...(measured ? { measured } : { initialWidth: width, initialHeight: height }),
          ...(dragged?.nodeId === id && { zIndex: 10 }),
        });
      }
    }
    return result;
  }, [state, shown, data, sizes, canEdit, dragged?.nodeId, draft?.nodeId, kind]);
  const edges = useMemo(
    () => edgesOf(state, shown, data, presenting ? null : selectedNodeId),
    [state, shown, data, presenting, selectedNodeId],
  );

  // The export menu is outside the canvas; it asks for an image through the UI store.
  const latest = useRef({ shown, state });
  useEffect(() => {
    latest.current = { shown, state };
  });
  useEffect(() => {
    ui.setState({
      takePicture: async (format) => {
        // A selected node looks different; the image shows the map as it is.
        actions.select(null);
        await nextFrame();
        await nextFrame();
        const viewport = container.current?.querySelector<HTMLElement>('.react-flow__viewport');
        if (!container.current || !viewport) {
          throw new Error('The map is not on the screen.');
        }
        const { shown: places, state: current } = latest.current;
        const accepted = new Map(
          [...places].filter(([id]) => findNode(current, id)?.status === 'Accepted'),
        );
        return takePicture(
          viewport,
          boundsOf(accepted.size > 0 ? accepted : places),
          format,
          getComputedStyle(container.current).backgroundColor,
        );
      },
    });
    return () => {
      ui.setState({ takePicture: null });
    };
  }, [ui, actions]);

  const measure = useCallback((changes: NodeChangeset<FlowNode>) => {
    // Frames get their size from the nodes in them.
    const measurements = changes
      .getByType('dimensions')
      .filter(({ id }) => !id.startsWith('frame-'));
    setSizes((current) => {
      const next = new Map(current);
      let hasChanged = false;
      for (const { id, dimensions } of measurements) {
        if (dimensions) {
          const { width, height } = dimensions;
          const known = current.get(id);
          if (known?.width !== width || known.height !== height) {
            next.set(id, { width, height });
            hasChanged = true;
          }
        }
      }
      return hasChanged ? next : current;
    });
  }, []);

  function fit(duration: number) {
    const size = container.current?.getBoundingClientRect();
    if (size && size.width > 0 && layout.size > 0) {
      const viewport = getViewportForBounds(
        boundsOf(layout),
        size.width,
        // The bar at the bottom covers a part of the canvas.
        size.height - 64,
        zoomRange.min,
        1.1,
        // Links along the outside are a little wider than the nodes.
        size.width < 600 ? '24px' : '88px',
      );
      void flow.setViewport(viewport, { duration });
    }
  }

  const fitAgain = useEffectEvent(() => {
    fit(prefersReducedMotion ? 0 : 250);
  });
  useEffect(() => {
    fitAgain();
  }, [focusId, fitRequest]);

  // A node that is selected with the keyboard, the outline or a suggestion can be out of sight.
  const activeId = draft?.nodeId ?? selectedNodeId;
  const bringIntoView = useEffectEvent((id: string) => {
    const place = target.get(id);
    const size = container.current?.getBoundingClientRect();
    // Without a size there is nothing to see, and the numbers below would not be numbers.
    if (!place || !size?.width || !size.height) {
      return;
    }
    const { x, y, zoom } = flow.getViewport();
    const isVisible = (position: number, length: number) => position > 60 && position < length - 60;
    if (!isVisible(place.x * zoom + x, size.width) || !isVisible(place.y * zoom + y, size.height)) {
      void flow.setCenter(place.x, place.y, { zoom, duration: prefersReducedMotion ? 0 : 250 });
    }
  });
  useEffect(() => {
    if (activeId !== null) {
      bringIntoView(activeId);
    }
  }, [activeId]);

  // The text box in a node takes the keyboard; give it back to the canvas afterwards.
  const wasTyping = useRef(false);
  useEffect(() => {
    if (wasTyping.current && !isTyping && document.activeElement === document.body) {
      container.current?.focus({ preventScroll: true });
    }
    wasTyping.current = isTyping;
  }, [isTyping]);

  const selected = selectedNodeId === null ? undefined : findNode(state, selectedNodeId);

  const onNodeClick: NodeMouseHandler<FlowNode> = (_, node) => {
    if (node.type === 'map' && !actions.linkTo(node.id)) {
      actions.select(node.id);
    }
  };
  const onNodeContextMenu: NodeMouseHandler<FlowNode> = (event, node) => {
    if (node.type === 'map' && !isPresenting(ui.getState())) {
      event.preventDefault();
      actions.openNodeMenu(node.id, event.clientX, event.clientY);
    }
  };
  /** Shift+F10 or the menu key: the menu of the selected node, below its card. */
  const openMenuOfSelected = (): boolean => {
    const { selectedNodeId: id } = ui.getState();
    const card = id === null ? null : container.current?.querySelector(`[data-node="${id}"]`);
    if (id === null || !card || isPresenting(ui.getState())) {
      return false;
    }
    const { left, bottom } = card.getBoundingClientRect();
    actions.openNodeMenu(id, left, bottom);
    return true;
  };
  const onNodeDrag: OnNodeDrag<FlowNode> = (event, { id, position }) => {
    const pointer =
      'clientX' in event
        ? flow.screenToFlowPosition({ x: event.clientX, y: event.clientY })
        : position;
    const node = findNode(state, id);
    const below = nodeAt(layout, pointer, id);
    const parent = below === null ? undefined : findNode(state, below);
    ui.setState({
      dragged: { nodeId: id, position },
      dropTargetId: node && parent && canMove(state, node, parent) ? parent.id : null,
    });
  };
  const onNodeDragStop: OnNodeDrag<FlowNode> = (_, { id, position }) => {
    // Also called after a click, when nothing has been dragged.
    if (ui.getState().dragged) {
      actions.drop(id, position, ui.getState().dropTargetId);
      ui.setState({ dragged: null, dropTargetId: null });
    }
  };

  return (
    <div
      ref={container}
      className={styles.canvas}
      role="application"
      tabIndex={0}
      aria-label={strings.canvas.label}
      aria-describedby="canvas-help"
      data-tabster={ownTabKey}
      onKeyDown={(event) => {
        const isMenuKey = event.key === 'ContextMenu' || (event.shiftKey && event.key === 'F10');
        if ((isMenuKey && openMenuOfSelected()) || handleKey(event, room, layout)) {
          event.preventDefault();
          event.stopPropagation();
        }
      }}
      onPaste={(event) => {
        // Text pasted while typing stays text.
        if (isTextField(event.target) || isPresenting(ui.getState())) {
          return;
        }
        if (room.actions.pasteList(event.clipboardData.getData('text/plain'))) {
          event.preventDefault();
        }
      }}
      onClick={() => {
        // Buttons on a node should not keep the keyboard for themselves, but a dialog should.
        const { activeElement } = document;
        if (
          ui.getState().newLink === null &&
          (activeElement === document.body || activeElement instanceof HTMLButtonElement)
        ) {
          container.current?.focus({ preventScroll: true });
        }
      }}
    >
      <p id="canvas-help" className={styles.hidden}>
        {strings.canvas.help}
      </p>
      <p role="status" className={styles.hidden}>
        {selected
          ? strings.canvas.selected(
              selected.label,
              strings.nodeTypes[selected.type],
              strings.statuses[selected.status],
            )
          : strings.canvas.nothingSelected}
      </p>
      <ReactFlow<FlowNode, BranchEdgeType | LinkEdgeType>
        nodes={nodes}
        edges={edges}
        nodeTypes={nodeTypes}
        edgeTypes={edgeTypes}
        nodeOrigin={[0.5, 0.5]}
        minZoom={zoomRange.min}
        maxZoom={zoomRange.max}
        nodesDraggable={canEdit}
        nodesConnectable={canEdit}
        nodesFocusable={false}
        edgesFocusable={false}
        elementsSelectable={false}
        disableKeyboardA11y
        deleteKeyCode={null}
        selectionKeyCode={null}
        multiSelectionKeyCode={null}
        panActivationKeyCode={null}
        zoomActivationKeyCode={null}
        zoomOnDoubleClick={false}
        nodeDragThreshold={4}
        connectionMode={ConnectionMode.Loose}
        isValidConnection={({ source, target: end }) => canLink(state, source, end)}
        onInit={() => {
          fit(0);
        }}
        onNodesChange={measure}
        onNodeClick={onNodeClick}
        onNodeContextMenu={onNodeContextMenu}
        onNodeDragStart={(_, node) => {
          if (node.type === 'map') {
            actions.select(node.id);
          }
        }}
        onNodeDrag={onNodeDrag}
        onNodeDragStop={onNodeDragStop}
        onEdgeClick={(_, edge) => {
          if (edge.type === 'link') {
            actions.selectLink(edge.id);
          }
        }}
        onPaneClick={() => {
          actions.cancelLink();
          actions.select(null);
        }}
        onConnect={({ source, target: end }) => {
          actions.startLink(source, end);
        }}
      >
        <Background gap={24} size={1.2} color={tokens.colorNeutralStroke1} />
        <MiniMap<FlowNode>
          pannable
          zoomable
          // Above the bar at the bottom.
          offsetScale={4}
          style={{ width: 168, height: 112, marginBottom: 72 }}
          className={styles.minimap}
          ariaLabel={strings.canvas.minimap}
          nodeBorderRadius={12}
          nodeColor={(item) =>
            item.type !== 'map'
              ? 'transparent'
              : item.data.isRoot
                ? tokens.colorBrandBackground
                : (nodeLook[item.data.node.type].line ?? nodeLook[item.data.node.type].color)
          }
        />
      </ReactFlow>
      <ZoomControls />
      <NodeMenu
        onClosed={() => {
          // Back to the canvas, unless the choice opened something to type in.
          requestAnimationFrame(() => {
            if (document.activeElement === document.body) {
              container.current?.focus({ preventScroll: true });
            }
          });
        }}
      />
    </div>
  );
}

function nextFrame(): Promise<void> {
  return new Promise((resolve) => {
    requestAnimationFrame(() => {
      resolve();
    });
  });
}

function isTextField(target: EventTarget): boolean {
  return (
    target instanceof HTMLInputElement ||
    target instanceof HTMLTextAreaElement ||
    (target instanceof HTMLElement && target.isContentEditable)
  );
}
