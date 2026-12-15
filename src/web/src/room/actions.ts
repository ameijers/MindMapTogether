import type { Placed } from '../map/layout';
import { saveNodeInfo, saveNoteLength, type NodeInfo, type NoteLength } from '../canvas/nodeInfo';
import type { MapStore } from '../map/mapStore';
import { canLink, canMove, cleanStyle, cleanTask } from '../map/rules';
import { activeLinks, ancestorsOf, childrenOf, findNode, type MapState } from '../map/state';
import { groupOf } from '../map/structure';
import {
  limits,
  type NodeGroup,
  type NodeStyle,
  type NodeTask,
  type NodeType,
  type OperationPayload,
  type Position,
  type Priority,
  type Relation,
  type SourceRef,
} from '../map/types';
import { readList, toNewNodes } from '../paste/pasteList';
import { strings } from '../strings';
import { neighbour, type Direction } from './neighbour';
import {
  notify,
  saveBranchColors,
  type Playback,
  type RightTab,
  type Search,
  type TypingPlace,
  type UiState,
  type UiStore,
} from './uiStore';

export type Actions = ReturnType<typeof createActions>;

/** What a line that somebody drew between two nodes means. */
export type LinkChoice = Relation | 'Under';

/** What somebody can do on the map, with the mouse, the keyboard or a panel. */
export function createActions(map: MapStore, ui: UiStore, canEdit: () => boolean) {
  const view = (): MapState | null => map.getState().view;

  function submit(payload: OperationPayload): void {
    if (canEdit()) {
      map.submit(payload);
    }
  }

  function select(nodeId: string | null): void {
    ui.setState(({ detailsNodeId }) => ({
      selectedNodeId: nodeId,
      selectedLinkId: null,
      // Open details follow the selection.
      detailsNodeId: detailsNodeId === null ? null : nodeId,
    }));
  }

  function startDraft(
    parentId: string,
    beforeNodeId: string | null,
    typingIn: TypingPlace = 'canvas',
  ): void {
    const state = view();
    // A ghost cannot have accepted nodes below it.
    if (!canEdit() || !state || findNode(state, parentId)?.status !== 'Accepted') {
      return;
    }
    ui.setState(({ collapsed }) => ({
      draft: { nodeId: crypto.randomUUID(), parentId, beforeNodeId },
      editingNodeId: null,
      typingIn,
      collapsed: without(collapsed, parentId),
    }));
  }

  function addChild(nodeId: string | null, typingIn: TypingPlace = 'canvas'): void {
    const parentId = nodeId ?? view()?.rootNodeId;
    if (parentId !== undefined) {
      startDraft(parentId, null, typingIn);
    }
  }

  function addSibling(nodeId: string, typingIn: TypingPlace = 'canvas'): void {
    const state = view();
    const node = state && findNode(state, nodeId);
    if (!state || !node) {
      return;
    }
    if (node.parentId === null || ui.getState().focusId === node.id) {
      addChild(nodeId, typingIn);
      return;
    }
    const siblings = childrenOf(state, node.parentId);
    const next = siblings[siblings.findIndex((sibling) => sibling.id === node.id) + 1];
    startDraft(node.parentId, next?.id ?? null, typingIn);
  }

  function finishDraft(label: string): void {
    const { draft } = ui.getState();
    if (!draft) {
      return;
    }
    ui.setState({ draft: null });
    if (label.trim()) {
      submit({ kind: 'AddNode', ...draft, label: label.trim() });
      select(draft.nodeId);
    } else {
      select(draft.parentId);
    }
  }

  function edit(nodeId: string, typingIn: TypingPlace = 'canvas'): void {
    if (canEdit()) {
      ui.setState({
        editingNodeId: nodeId,
        selectedNodeId: nodeId,
        selectedLinkId: null,
        typingIn,
      });
    }
  }

  /** Moves a node to another place in the tree, as the outline does with the keyboard. */
  function moveTo(nodeId: string, newParentId: string, beforeNodeId: string | null): boolean {
    const state = view();
    const node = state && findNode(state, nodeId);
    const parent = state && findNode(state, newParentId);
    if (!canEdit() || !state || !node || !parent || !canMove(state, node, parent)) {
      return false;
    }
    if (node.parentId === newParentId) {
      const siblings = childrenOf(state, newParentId);
      const after = siblings[siblings.findIndex((sibling) => sibling.id === node.id) + 1];
      // Already there.
      if ((after?.id ?? null) === beforeNodeId) {
        return false;
      }
    }
    // A place set by hand belongs to the old parent.
    if (node.manualPosition && node.parentId !== newParentId) {
      submit({ kind: 'SetNodePosition', nodeId, position: null });
    }
    submit({ kind: 'MoveNode', nodeId, newParentId, beforeNodeId });
    return true;
  }

  /** The siblings of a node and its place among them. */
  function placeOf(nodeId: string) {
    const state = view();
    const node = state && findNode(state, nodeId);
    if (!state || !node || node.parentId === null) {
      return null;
    }
    const siblings = childrenOf(state, node.parentId);
    return {
      state,
      node,
      parentId: node.parentId,
      siblings,
      index: siblings.findIndex((sibling) => sibling.id === nodeId),
    };
  }

  /** Makes a node the last child of the sibling above it. */
  function indent(nodeId: string): boolean {
    const place = placeOf(nodeId);
    const above = place?.siblings[place.index - 1];
    return above ? moveTo(nodeId, above.id, null) : false;
  }

  /** Puts a node right after its parent. */
  function outdent(nodeId: string): boolean {
    const place = placeOf(nodeId);
    const parent = place && findNode(place.state, place.parentId);
    if (!place || !parent || parent.parentId === null) {
      return false;
    }
    const uncles = childrenOf(place.state, parent.parentId);
    const after = uncles[uncles.findIndex((uncle) => uncle.id === parent.id) + 1];
    return moveTo(nodeId, parent.parentId, after?.id ?? null);
  }

  /** One place up or down among its siblings. */
  function shift(nodeId: string, step: 1 | -1): boolean {
    const place = placeOf(nodeId);
    if (!place) {
      return false;
    }
    const target = place.index + step;
    if (target < 0 || target >= place.siblings.length) {
      return false;
    }
    // Before the sibling above, or before the one after the sibling below.
    const before = step === -1 ? place.siblings[target] : place.siblings[target + 1];
    return moveTo(nodeId, place.parentId, before?.id ?? null);
  }

  function finishEdit(nodeId: string, label: string): void {
    ui.setState({ editingNodeId: null });
    const state = view();
    const node = state && findNode(state, nodeId);
    const text = label.trim();
    if (!node || !text) {
      return;
    }
    if (text !== node.label) {
      submit({ kind: 'UpdateNode', nodeId, label: text });
    }
    // Who rewrites a suggestion wants to keep it.
    if (node.status === 'Proposed') {
      accept(nodeId);
    }
  }

  function accept(suggestionId: string): void {
    submit({ kind: 'AcceptSuggestion', suggestionId });
  }

  function remove(): void {
    const { selectedNodeId, selectedLinkId } = ui.getState();
    const state = view();
    if (selectedLinkId !== null) {
      submit({ kind: 'DeleteEdge', edgeId: selectedLinkId });
      ui.setState({ selectedLinkId: null });
      return;
    }

    const node = state && selectedNodeId !== null ? findNode(state, selectedNodeId) : undefined;
    if (!state || !node || node.id === state.rootNodeId || !canEdit()) {
      return;
    }
    const siblings = node.parentId === null ? [] : childrenOf(state, node.parentId);
    const index = siblings.findIndex((sibling) => sibling.id === node.id);
    submit(
      node.status === 'Proposed'
        ? { kind: 'RejectSuggestion', suggestionId: node.id }
        : { kind: 'DeleteNode', nodeId: node.id },
    );
    select((siblings[index + 1] ?? siblings[index - 1])?.id ?? node.parentId);
  }

  function toggleCollapsed(nodeId: string): void {
    const state = view();
    if (state && childrenOf(state, nodeId).length > 0 && nodeId !== state.rootNodeId) {
      ui.setState(({ collapsed }) => ({
        collapsed: collapsed.has(nodeId)
          ? without(collapsed, nodeId)
          : new Set(collapsed).add(nodeId),
      }));
    }
  }

  /** Makes sure that a node can be seen, and selects it. */
  function reveal(nodeId: string): void {
    const state = view();
    const node = state && findNode(state, nodeId);
    if (!state || !node) {
      return;
    }
    const above = ancestorsOf(state, node).map((ancestor) => ancestor.id);
    ui.setState(({ collapsed, focusId }) => ({
      collapsed: new Set([...collapsed].filter((id) => !above.includes(id))),
      focusId: focusId !== null && (above.includes(focusId) || focusId === nodeId) ? focusId : null,
    }));
    select(nodeId);
  }

  /** Dropped on another node: move it there. Dropped elsewhere: remember the place. */
  function drop(nodeId: string, position: Position, targetId: string | null): void {
    const state = view();
    const node = state && findNode(state, nodeId);
    if (!state || !node) {
      return;
    }
    const target = targetId === null ? undefined : findNode(state, targetId);
    if (target && canMove(state, node, target)) {
      if (node.manualPosition) {
        submit({ kind: 'SetNodePosition', nodeId, position: null });
      }
      if (target.id !== node.parentId) {
        submit({ kind: 'MoveNode', nodeId, newParentId: target.id });
      }
    } else if (ui.getState().focusId === null) {
      submit({
        kind: 'SetNodePosition',
        nodeId,
        position: { x: Math.round(position.x), y: Math.round(position.y) },
      });
    }
  }

  function resetLayout(): void {
    const state = view();
    for (const node of Object.values(state?.nodes ?? {})) {
      if (node.manualPosition && state && findNode(state, node.id)) {
        submit({ kind: 'SetNodePosition', nodeId: node.id, position: null });
      }
    }
  }

  function fit(): void {
    ui.setState(({ fitRequest }) => ({ fitRequest: fitRequest + 1 }));
  }

  function startLink(fromId: string, toId: string): void {
    const state = view();
    if (canEdit() && state && canLink(state, fromId, toId)) {
      ui.setState({ newLink: { fromId, toId } });
    }
  }

  /** A relation makes a link; "Under" puts the second node under the first one as well. */
  function finishLink(choice: LinkChoice | null): void {
    const { newLink } = ui.getState();
    ui.setState({ newLink: null });
    if (!newLink || choice === null) {
      return;
    }
    if (choice === 'Under') {
      submit({ kind: 'AddParent', nodeId: newLink.toId, parentId: newLink.fromId });
    } else {
      submit({ kind: 'AddEdge', edgeId: crypto.randomUUID(), ...newLink, relation: choice });
    }
  }

  function showTab(rightTab: RightTab): void {
    ui.setState({ rightTab, isRightOpen: true, detailsNodeId: null, reviewedRunId: null });
  }

  function setSlide(slide: number | null): void {
    ui.setState(slide === null ? { slide } : { slide, selectedNodeId: null, selectedLinkId: null });
  }

  return {
    submit,
    select,
    selectLink: (linkId: string | null) => {
      ui.setState({ selectedLinkId: linkId, selectedNodeId: null });
    },
    addChild,
    addSibling,
    finishDraft,
    cancelDraft: () => {
      const { draft } = ui.getState();
      ui.setState({ draft: null });
      select(draft?.parentId ?? null);
    },
    edit,
    finishEdit,
    cancelEdit: () => {
      ui.setState({ editingNodeId: null });
    },
    accept,
    reject: (suggestionId: string) => {
      submit({ kind: 'RejectSuggestion', suggestionId });
    },
    setType: (nodeId: string, nodeType: NodeType) => {
      submit({ kind: 'UpdateNode', nodeId, nodeType });
    },
    setPriority: (nodeId: string, priority: Priority | null) => {
      submit({ kind: 'SetPriority', nodeId, priority });
    },
    setTask: (nodeId: string, task: NodeTask) => {
      submit({ kind: 'SetTask', nodeId, task: cleanTask(task) });
    },
    setStyle: (nodeId: string, style: NodeStyle) => {
      submit({ kind: 'SetStyle', nodeId, style: cleanStyle(style) });
    },
    /** Starts a group with this node in it, or opens the group that it is in. */
    makeGroup: (nodeId: string) => {
      const state = view();
      const node = state && findNode(state, nodeId);
      if (!canEdit() || !state || !node || node.parentId === null || node.status !== 'Accepted') {
        return;
      }
      if (!groupOf(state, node)) {
        submit({
          kind: 'SetGroup',
          parentId: node.parentId,
          groupId: crypto.randomUUID(),
          label: strings.groups.defaultName,
          color: 'Teal',
          nodeIds: [node.id],
        });
      }
      select(node.id);
      ui.setState({ detailsNodeId: node.id, isRightOpen: true });
    },
    setGroup: (parentId: string, group: NodeGroup) => {
      submit({
        kind: 'SetGroup',
        parentId,
        groupId: group.id,
        label: group.label,
        color: group.color,
        nodeIds: group.nodeIds,
      });
    },
    deleteGroup: (parentId: string, groupId: string) => {
      submit({ kind: 'DeleteGroup', parentId, groupId });
    },
    removeParent: (nodeId: string, parentId: string) => {
      submit({ kind: 'RemoveParent', nodeId, parentId });
    },
    setDone: (nodeId: string, done: boolean) => {
      const node = view()?.nodes[nodeId];
      const task = node?.task ?? { done: false, owner: null, dueDate: null };
      submit({ kind: 'SetTask', nodeId, task: cleanTask({ ...task, done }) });
    },
    setTags: (nodeId: string, tags: readonly string[]) => {
      submit({ kind: 'UpdateNode', nodeId, tags: [...tags] });
    },
    indent,
    outdent,
    moveUp: (nodeId: string) => shift(nodeId, -1),
    moveDown: (nodeId: string) => shift(nodeId, 1),
    openSearch: () => {
      ui.setState(({ search }) => ({ search: search ?? { query: '', index: 0 } }));
    },
    setSearch: (search: Search) => {
      ui.setState({ search });
    },
    closeSearch: () => {
      ui.setState({ search: null });
    },
    /**
     * Puts a pasted list below a node: the selected one, or the central topic. Returns false when the
     * text is not a list, so that it can be pasted as text.
     */
    pasteList: (text: string, nodeId: string | null = null): boolean => {
      const state = view();
      const lines = readList(text);
      const parent =
        state && findNode(state, nodeId ?? ui.getState().selectedNodeId ?? state.rootNodeId);
      if (!canEdit() || !parent || lines.length < 2) {
        return false;
      }
      if (parent.status !== 'Accepted') {
        notify(ui, strings.paste.notOnSuggestion);
        return true;
      }
      if (lines.length > limits.newNodes) {
        notify(ui, strings.paste.tooMany(lines.length));
        return true;
      }
      const nodes = toNewNodes(lines, () => crypto.randomUUID());
      submit({ kind: 'AddNodes', parentId: parent.id, nodes });
      ui.setState(({ collapsed }) => ({ collapsed: without(collapsed, parent.id) }));
      notify(ui, strings.paste.added(nodes.length, parent.label), 'success');
      return true;
    },
    /** Opens the right-click menu of a node, at a place on the screen. */
    openNodeMenu: (nodeId: string, x: number, y: number) => {
      select(nodeId);
      ui.setState({ nodeMenu: { nodeId, x, y }, linkFrom: null });
    },
    closeNodeMenu: () => {
      ui.setState({ nodeMenu: null });
    },
    /** A link from this node, to the node that is clicked or chosen next. */
    linkFrom: (nodeId: string) => {
      if (canEdit()) {
        ui.setState({ linkFrom: nodeId });
        notify(ui, strings.nodeMenu.linkHow, 'info');
      }
    },
    /** Goes on with a link chosen from the menu. Returns whether one was waiting. */
    linkTo: (nodeId: string) => {
      const { linkFrom } = ui.getState();
      if (linkFrom === null) {
        return false;
      }
      ui.setState({ linkFrom: null });
      if (nodeId !== linkFrom) {
        startLink(linkFrom, nodeId);
      }
      return true;
    },
    cancelLink: () => {
      const waiting = ui.getState().linkFrom !== null;
      ui.setState({ linkFrom: null });
      return waiting;
    },
    /** Removes every link between this node and others; suggested ones are rejected. */
    removeLinks: (nodeId: string) => {
      const state = view();
      if (!state || !canEdit()) {
        return;
      }
      const links = activeLinks(state).filter(
        (link) => link.fromId === nodeId || link.toId === nodeId,
      );
      for (const link of links) {
        submit(
          link.status === 'Proposed'
            ? { kind: 'RejectSuggestion', suggestionId: link.id }
            : { kind: 'DeleteEdge', edgeId: link.id },
        );
      }
      if (links.length > 0) {
        notify(ui, strings.nodeMenu.linksRemoved(links.length), 'success');
      }
    },
    setNodeInfo: (nodeInfo: NodeInfo) => {
      saveNodeInfo(nodeInfo);
      ui.setState({ nodeInfo });
    },
    /** Notes on the cards: off, the first line, or all of it. */
    setNotes: (shown: 'off' | NoteLength) => {
      const { nodeInfo } = ui.getState();
      const next = new Set(nodeInfo);
      if (shown === 'off') {
        next.delete('notes');
      } else {
        next.add('notes');
        saveNoteLength(shown);
        ui.setState({ noteLength: shown });
      }
      saveNodeInfo(next);
      ui.setState({ nodeInfo: next });
    },
    toggleBranchColors: () => {
      const isOn = !ui.getState().branchColors;
      saveBranchColors(isOn);
      ui.setState({ branchColors: isOn });
    },
    setSlide,
    /** Plays the history back; the map can only be looked at meanwhile. */
    startPlayback: () => {
      ui.setState({
        playback: {
          version: map.getState().confirmed?.version ?? 0,
          isPlaying: false,
          speed: 4,
          timeline: null,
        },
        draft: null,
        editingNodeId: null,
        newLink: null,
        focusId: null,
      });
    },
    setPlayback: (change: Partial<Playback>) => {
      ui.setState(({ playback }) => ({ playback: playback && { ...playback, ...change } }));
    },
    stopPlayback: () => {
      ui.setState({ playback: null });
    },
    remove,
    toggleCollapsed,
    reveal,
    drop,
    resetLayout: () => {
      resetLayout();
      fit();
    },
    fit,
    startLink,
    finishLink,
    showTab,
    /** Shows what one run of the agents suggests. */
    reviewRun: (runId: string) => {
      showTab('suggestions');
      ui.setState({ reviewedRunId: runId });
    },
    showMessage: (messageId: string) => {
      showTab('chat');
      ui.setState({ messageToShow: messageId });
    },
    openDetails: (nodeId: string | null) => {
      ui.setState((state) => ({
        detailsNodeId: nodeId,
        isRightOpen: nodeId === null ? state.isRightOpen : true,
      }));
    },
    toggleFocus: () => {
      ui.setState(({ focusId, selectedNodeId }) => ({
        focusId: focusId === null && selectedNodeId !== view()?.rootNodeId ? selectedNodeId : null,
      }));
    },
    navigate: (direction: Direction, layout: ReadonlyMap<string, Placed>) => {
      const state = view();
      const next = state && neighbour(layout, ui.getState().selectedNodeId, direction);
      if (next) {
        select(next);
      }
    },
    highlight: (nodeIds: readonly string[]) => {
      ui.setState({ highlighted: new Set(nodeIds) });
    },
    /** Puts a question about a node in the chat box. The person decides whether to send it. */
    askAbout: (nodeId: string, agentName: string, text: string) => {
      showTab('chat');
      ui.setState({ composer: { text: `@${agentName} ${text}`, linkedNodeIds: [nodeId] } });
    },
    openDocument: (documentId: string, source: SourceRef | null = null) => {
      ui.setState({ openDocument: { documentId, source } });
    },
    notify: (text: string) => {
      notify(ui, text);
    },
    setUi: (change: Partial<UiState>) => {
      ui.setState(change);
    },
    undo: () => {
      if (canEdit()) {
        map.undo();
      }
    },
    redo: () => {
      if (canEdit()) {
        map.redo();
      }
    },
  };
}

function without<T>(items: ReadonlySet<T>, item: T): ReadonlySet<T> {
  const result = new Set(items);
  result.delete(item);
  return result;
}
