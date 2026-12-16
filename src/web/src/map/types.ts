// The JSON of the API (src/MindMapTogether.Api/Contracts and src/MindMapTogether.Domain). Keep in step.

export const outcomeTypes = ['Free', 'Plan', 'ProductConcept', 'BusinessCase', 'Decision'] as const;
export type OutcomeType = (typeof outcomeTypes)[number];

export const phases = ['Seed', 'Diverge', 'Ground', 'Challenge', 'Converge', 'Shape'] as const;
export type Phase = (typeof phases)[number];

export const nodeTypes = ['Idea', 'Question', 'Risk', 'Evidence', 'Decision', 'Action'] as const;
export type NodeType = (typeof nodeTypes)[number];

export const priorities = ['Low', 'Medium', 'High'] as const;
export type Priority = (typeof priorities)[number];

export const relations = ['RelatedTo', 'DependsOn', 'Contradicts', 'Supports'] as const;
export type Relation = (typeof relations)[number];

/** What the Facilitator thinks a new link means, while somebody chooses. */
export interface RelationSuggestion {
  /** Null when the suggestion is to put the second node under the first one too. */
  readonly relation: Relation | null;
  readonly reason: string;
  /** Older servers do not send this. */
  readonly under?: boolean;
}

/** The lists of the outcome. The summary is a single text. */
export const outcomeSections = ['KeyIdeas', 'Decisions', 'OpenQuestions', 'NextSteps'] as const;
export type OutcomeSection = (typeof outcomeSections)[number];

export type SuggestionStatus = 'Accepted' | 'Proposed' | 'Rejected';
export type MapRole = 'Viewer' | 'Editor' | 'Owner';
export type MessageKind = 'Message' | 'HandRaise' | 'Summary' | 'Checkpoint' | 'System';

export interface Actor {
  readonly kind: 'Human' | 'Agent' | 'System';
  readonly id: string;
  readonly displayName: string;
}

export interface Position {
  readonly x: number;
  readonly y: number;
}

export interface SourceRef {
  readonly kind: 'Document' | 'Web';
  readonly documentId: string;
  readonly title: string;
  readonly location: string | null;
  readonly snippet: string | null;
  readonly url: string | null;
  /** Nodes from before maps had documents do not have this. */
  readonly passageId?: string | null;
}

export type DocumentFormat = 'Pdf' | 'Word' | 'PowerPoint' | 'Markdown' | 'Text' | 'WebPage';
export type DocumentStatus = 'Processing' | 'Ready' | 'Failed';

/** A file or a link that belongs to a map. */
export interface MapDocument {
  readonly id: string;
  readonly kind: 'File' | 'Link';
  readonly format: DocumentFormat;
  readonly title: string;
  readonly url: string | null;
  readonly sizeBytes: number;
  readonly status: DocumentStatus;
  readonly error: string | null;
  /** Also while it is being read again. */
  readonly hasText: boolean;
  readonly pageCount: number | null;
  readonly isTruncated: boolean;
  readonly addedBy: Actor;
  readonly addedAt: string;
  readonly readAt: string | null;
}

export interface DocumentList {
  /** False when the services for documents are not set up. */
  readonly isAvailable: boolean;
  /** Whether the owner can let the agents search the internet. */
  readonly isInternetAvailable: boolean;
  readonly maxFileMegabytes: number;
  readonly maxDocuments: number;
  readonly maxPages: number;
  readonly documents: readonly MapDocument[];
}

export interface DocumentPassage {
  readonly id: string;
  /** Markdown. */
  readonly text: string;
  readonly page: number | null;
  readonly section: string | null;
}

export interface DocumentText {
  readonly document: MapDocument;
  readonly passages: readonly DocumentPassage[];
}

export interface DocumentChange {
  readonly mapId: string;
  readonly documentId: string;
  /** Null when the document was deleted. */
  readonly status: DocumentStatus | null;
  readonly error: string | null;
}

/** An action as a task. Only people set it. */
export interface NodeTask {
  readonly done: boolean;
  /** Free text: a name, a team or an email address. */
  readonly owner: string | null;
  /** yyyy-mm-dd */
  readonly dueDate: string | null;
}

export const nodeColors = [
  'Red',
  'Orange',
  'Yellow',
  'Green',
  'Teal',
  'Blue',
  'Purple',
  'Pink',
  'Grey',
] as const;
export type NodeColor = (typeof nodeColors)[number];

export const nodeIcons = [
  'Star',
  'Flag',
  'Heart',
  'Lightbulb',
  'Warning',
  'Question',
  'Check',
  'Clock',
  'Calendar',
  'Money',
  'People',
  'Person',
  'Location',
  'Target',
  'Rocket',
  'Lock',
  'Chat',
  'Document',
  'Leaf',
  'Trophy',
  'ThumbUp',
  'ThumbDown',
  'Fire',
  'Pin',
] as const;
export type NodeIcon = (typeof nodeIcons)[number];

/** Rounded is the standard card; Underline is only the text on a line. */
export const nodeShapes = ['Rounded', 'Pill', 'Square', 'Underline'] as const;
export type NodeShape = (typeof nodeShapes)[number];

/** The look of a node, chosen by people. Everyone sees the same. */
export interface NodeStyle {
  readonly color: NodeColor | null;
  readonly icon: NodeIcon | null;
  readonly shape: NodeShape | null;
}

/** A node of a pasted list. Without a parent it goes below the parent of the list. */
export interface NewNode {
  readonly nodeId: string;
  readonly parentId: string | null;
  readonly label: string;
  readonly nodeType?: NodeType;
}

export interface MapNode {
  readonly id: string;
  readonly mapId: string;
  readonly parentId: string | null;
  readonly label: string;
  readonly body: string | null;
  readonly type: NodeType;
  readonly status: SuggestionStatus;
  readonly createdBy: Actor;
  readonly sources: readonly SourceRef[];
  readonly priority: Priority | null;
  readonly manualPosition: Position | null;
  readonly order: number;
  readonly tags: readonly string[];
  readonly runId: string | null;
  readonly isDeleted: boolean;
  /** Only shown on actions. Kept when the type changes. Older snapshots do not have it. */
  readonly task?: NodeTask | null;
  /** Older snapshots do not have it. */
  readonly style?: NodeStyle | null;
  /** Other nodes it is also under, besides its home parent. Null or missing when there are none. */
  readonly extraParentIds?: readonly string[] | null;
  /** Frames around some of its children. Null or missing when there are none. */
  readonly groups?: readonly NodeGroup[] | null;
}

/** A named, coloured frame around some children of one node. */
export interface NodeGroup {
  readonly id: string;
  readonly label: string;
  readonly color: NodeColor;
  readonly nodeIds: readonly string[];
}

/** A cross-link between two nodes. Branches of the tree follow from the parent of a node. */
export interface MapLink {
  readonly id: string;
  readonly mapId: string;
  readonly fromId: string;
  readonly toId: string;
  readonly relation: Relation;
  readonly status: SuggestionStatus;
  readonly createdBy: Actor;
  readonly runId: string | null;
  readonly isDeleted: boolean;
}

export type OperationPayload =
  | {
      readonly kind: 'AddNode';
      readonly nodeId: string;
      readonly parentId: string;
      readonly label: string;
      readonly nodeType?: NodeType;
      readonly body?: string | null;
      readonly sources?: readonly SourceRef[] | null;
      readonly priority?: Priority | null;
      readonly tags?: readonly string[] | null;
      readonly beforeNodeId?: string | null;
    }
  | {
      readonly kind: 'UpdateNode';
      readonly nodeId: string;
      readonly label?: string | null;
      readonly body?: string | null;
      readonly nodeType?: NodeType | null;
      readonly sources?: readonly SourceRef[] | null;
      readonly tags?: readonly string[] | null;
    }
  | {
      readonly kind: 'MoveNode';
      readonly nodeId: string;
      readonly newParentId: string;
      readonly beforeNodeId?: string | null;
    }
  | {
      readonly kind: 'SetNodePosition';
      readonly nodeId: string;
      readonly position: Position | null;
    }
  | { readonly kind: 'DeleteNode'; readonly nodeId: string }
  | {
      readonly kind: 'AddEdge';
      readonly edgeId: string;
      readonly fromId: string;
      readonly toId: string;
      readonly relation: Relation;
    }
  | { readonly kind: 'DeleteEdge'; readonly edgeId: string }
  | { readonly kind: 'MergeNodes'; readonly nodeIds: readonly string[]; readonly label: string }
  | {
      readonly kind: 'SetPriority';
      readonly nodeId: string;
      readonly priority: Priority | null;
    }
  | { readonly kind: 'AcceptSuggestion'; readonly suggestionId: string }
  | { readonly kind: 'RejectSuggestion'; readonly suggestionId: string }
  | { readonly kind: 'AcceptRun'; readonly runId: string }
  | { readonly kind: 'RejectRun'; readonly runId: string }
  | { readonly kind: 'SetPhase'; readonly phase: Phase }
  // Only the Builder sends the lists as well. People change one item at a time.
  | { readonly kind: 'UpdateOutcome'; readonly summary?: string | null }
  | {
      readonly kind: 'SetOutcomeItem';
      readonly section: OutcomeSection;
      readonly itemId: string;
      readonly text: string;
      readonly detail?: string | null;
      readonly owner?: string | null;
      readonly dueDate?: string | null;
    }
  | {
      readonly kind: 'RemoveOutcomeItem';
      readonly section: OutcomeSection;
      readonly itemId: string;
    }
  | {
      readonly kind: 'AddNodes';
      readonly parentId: string;
      readonly nodes: readonly NewNode[];
      readonly beforeNodeId?: string | null;
    }
  | { readonly kind: 'SetTask'; readonly nodeId: string; readonly task: NodeTask | null }
  | { readonly kind: 'SetStyle'; readonly nodeId: string; readonly style: NodeStyle | null }
  | {
      readonly kind: 'SetGroup';
      readonly parentId: string;
      readonly groupId: string;
      readonly label: string;
      readonly color: NodeColor;
      readonly nodeIds: readonly string[];
    }
  | { readonly kind: 'DeleteGroup'; readonly parentId: string; readonly groupId: string }
  | { readonly kind: 'AddParent'; readonly nodeId: string; readonly parentId: string }
  | { readonly kind: 'RemoveParent'; readonly nodeId: string; readonly parentId: string }
  | { readonly kind: 'Undo'; readonly operationId: string };

/** An agent's proposal to change something that is already on the map. */
export interface ProposedChange {
  readonly id: string;
  readonly seq: number;
  readonly payload: OperationPayload;
  readonly status: SuggestionStatus;
  readonly createdBy: Actor;
  readonly runId: string | null;
  readonly createdAt: string;
}

export interface OutcomeItem {
  readonly id: string;
  readonly text: string;
  /** Next steps do not have this. */
  readonly detail?: string | null;
  /** Only next steps have an owner and a due date (yyyy-mm-dd). */
  readonly owner?: string | null;
  readonly dueDate?: string | null;
  /** The node it came from. */
  readonly nodeId: string | null;
  /** The person who wrote it; null when it belongs to the Builder. */
  readonly editedBy: Actor | null;
}

export interface Outcome {
  readonly mapId: string;
  readonly summary: string;
  readonly summaryEditedBy: Actor | null;
  readonly keyIdeas: readonly OutcomeItem[];
  readonly decisions: readonly OutcomeItem[];
  readonly openQuestions: readonly OutcomeItem[];
  readonly nextSteps: readonly OutcomeItem[];
  readonly updatedAt: string;
}

export interface Snapshot {
  readonly mapId: string;
  readonly version: number;
  readonly rootNodeId: string;
  readonly phase: Phase;
  readonly nodes: readonly MapNode[];
  readonly edges: readonly MapLink[];
  readonly proposedChanges: readonly ProposedChange[];
  readonly outcome: Outcome;
}

/** The new value of everything an operation changed. */
export interface OperationChanges {
  readonly nodes: readonly MapNode[];
  readonly edges: readonly MapLink[];
  readonly proposedChanges: readonly ProposedChange[];
  readonly phase: Phase | null;
  readonly outcome: Outcome | null;
}

export interface Operation {
  readonly id: string;
  readonly mapId: string;
  readonly seq: number;
  readonly type: OperationPayload['kind'];
  readonly actor: Actor;
  readonly payload: OperationPayload;
  readonly status: SuggestionStatus;
  readonly runId: string | null;
  readonly clientOpId: string | null;
  readonly timestamp: string;
  readonly changes: OperationChanges;
  /** What the changed items were before; items that it added are not in it. Only in the log. */
  readonly before?: OperationChanges | null;
}

export interface OperationPage {
  readonly operations: readonly Operation[];
  readonly hasMore: boolean;
}

export interface OperationRejection {
  readonly mapId: string;
  readonly clientOpId: string | null;
  readonly reason: string;
  readonly message: string;
}

/** A question of an agent, with answers to choose from when there are any. */
export interface HumanQuestion {
  readonly text: string;
  readonly options: readonly string[];
}

/** A piece of a message that an agent is still writing. The first piece has no text. */
export interface MessageDelta {
  readonly mapId: string;
  readonly messageId: string;
  readonly author: Actor;
  /** Where this piece belongs in the text. */
  readonly offset: number;
  readonly delta: string;
  /** No message will follow. */
  readonly isCancelled: boolean;
}

export interface ChatMessage {
  readonly id: string;
  readonly mapId: string;
  readonly author: Actor;
  readonly kind: MessageKind;
  readonly content: string;
  readonly mentions: readonly string[];
  readonly linkedNodeIds: readonly string[];
  readonly runId: string | null;
  readonly clientMessageId: string | null;
  readonly createdAt: string;
  readonly questions: readonly HumanQuestion[] | null;
  /** The document that this message says is ready. */
  readonly documentId: string | null;
  /** What an agent needed to write this, with everything it looked up and suggested. */
  readonly cost: number | null;
  /** The result of a run. */
  readonly checkpoint: Checkpoint | null;
}

export type RunStatus = 'Running' | 'Completed' | 'Stopped' | 'BudgetReached' | 'Failed';

export type RunEndReason =
  | 'RoundsDone'
  | 'Enough'
  | 'NothingNew'
  | 'ManySuggestions'
  | 'BudgetReached'
  | 'StoppedByPerson'
  | 'Failed'
  | 'Interrupted';

/** What a run has brought to the map. */
export interface RunCounts {
  readonly nodes: number;
  /** Changes to what was there already, and links. */
  readonly changes: number;
  /** How many of the nodes are risks. */
  readonly risks: number;
  /** How many of the nodes did not need a review. */
  readonly accepted: number;
}

export interface Checkpoint {
  readonly status: RunStatus;
  readonly reason: RunEndReason;
  readonly rounds: number;
  readonly counts: RunCounts;
  readonly cost: number;
  readonly currency: string;
}

/** What one agent did in a round. */
export interface RunTurn {
  readonly agent: string;
  readonly text: string;
  readonly suggestions: number;
  readonly cost: number;
}

export interface RunRound {
  readonly number: number;
  /** Why these agents were chosen. */
  readonly plan: string;
  readonly turns: readonly RunTurn[];
}

export type AcceptancePolicy = 'ReviewAtCheckpoint' | 'AutoAcceptLowRisk';

/** "Let the team work": the agents work by themselves for a few rounds. */
export interface TeamRun {
  readonly mapId: string;
  readonly id: string;
  readonly status: RunStatus;
  /** Null while the team is working. */
  readonly endReason: RunEndReason | null;
  readonly roundsCompleted: number;
  readonly roundsRequested: number;
  readonly budget: number;
  readonly costSoFar: number;
  readonly policy: AcceptancePolicy;
  readonly focusNodeId: string | null;
  readonly goal: string | null;
  readonly startedBy: string;
  readonly startedAt: string;
  readonly endedAt: string | null;
  readonly counts: RunCounts;
  readonly rounds: readonly RunRound[];
}

export interface NewRun {
  readonly rounds: number;
  readonly budget: number;
  readonly policy: AcceptancePolicy;
  readonly focusNodeId: string | null;
  readonly goal: string | null;
}

export interface RunEstimate {
  readonly low: number;
  readonly high: number;
  readonly currency: string;
}

export interface MapUsage {
  readonly mapId: string;
  readonly mapCost: number;
  readonly currency: string;
}

export interface CostItem {
  /** An agent, or another user of paid services, such as "documents". */
  readonly agent: string;
  /** A model or another service. */
  readonly service: string;
  readonly cost: number;
}

/** What something has cost until now, the most expensive first. */
export interface CostOverview {
  readonly total: number;
  readonly budget: number;
  readonly currency: string;
  readonly items: readonly CostItem[];
}

export interface NewChatMessage {
  readonly clientMessageId: string;
  readonly content: string;
  readonly mentions: readonly string[];
  readonly linkedNodeIds: readonly string[];
}

export interface Presence {
  readonly mapId: string;
  readonly presenceId: string;
  readonly userId: string;
  readonly displayName: string;
  readonly isOnline: boolean;
  readonly isTyping: boolean;
}

export interface JoinedMap {
  readonly mapId: string;
  readonly version: number;
  readonly myRole: MapRole;
  readonly presenceId: string;
  readonly present: readonly Presence[];
  /** What an agent was already writing, as one piece. */
  readonly writing: MessageDelta | null;
  readonly team: TeamStatus;
  readonly settings: MapSettingsChange;
  readonly usage: MapUsage;
  /** Null when the team is not working by itself. */
  readonly run: TeamRun | null;
}

/** What the agents are doing, so that people know whose turn it is. */
export interface TeamStatus {
  readonly activity: 'Idle' | 'Waiting' | 'Choosing' | 'Working';
  /** Who has the floor, when the activity is Working. */
  readonly speaker: Actor | null;
  readonly next: readonly Actor[];
  /** They have just decided that nobody had to answer. */
  readonly hasNothingToAdd: boolean;
}

/** How far the agents go on a map. */
export const agentReaches = ['Focused', 'Thorough', 'Deep'] as const;
export type AgentReach = (typeof agentReaches)[number];

/** How much a model thinks before it answers. */
export const thinkingLevels = ['Low', 'Medium', 'High'] as const;
export type ThinkingLevel = (typeof thinkingLevels)[number];

/** The model and thinking that the owner chose for one agent on a map. */
export interface AgentModelChoice {
  readonly agentId: string;
  readonly deployment: string;
  readonly thinking: ThinkingLevel;
}

/** The most a brief can have. */
export const maxBriefLength = 2000;

export const mapLayouts = ['Balanced', 'Right', 'Down', 'Radial'] as const;
export type MapLayout = (typeof mapLayouts)[number];

/** What the owner of a map can change. Editors can change the layout and the brief too. */
export interface MapSettings {
  /** Whether the agents may search the internet for this map. */
  readonly webResearchEnabled: boolean;
  /** The most that one run can get. */
  readonly runBudget: number;
  readonly mapBudget: number;
  /** The same for everybody on the map. Older servers do not send it. */
  readonly layout?: MapLayout;
  /** Whether an agent suggests the relation of a new link. Older servers do not send it. */
  readonly suggestRelations?: boolean;
  /** How far the agents go. Older servers do not send it; for them it is Thorough. */
  readonly reach?: AgentReach;
  /** The facts about the situation that every agent reads. Older servers do not send it. */
  readonly brief?: string;
  /** Models and thinking chosen instead of the defaults. Older servers do not send it. */
  readonly agentModels?: readonly AgentModelChoice[];
}

export interface MapSettingsChange extends MapSettings {
  readonly mapId: string;
}

export interface MapMember {
  readonly userId: string;
  readonly displayName: string;
  readonly role: MapRole;
}

export interface MapInfo {
  readonly id: string;
  readonly title: string;
  readonly goal: string;
  readonly outcomeType: OutcomeType;
  readonly phase: Phase;
  readonly version: number;
  readonly myRole: MapRole;
  readonly members: readonly MapMember[];
  readonly settings: MapSettings & { readonly enabledAgents: readonly string[] };
  readonly createdAt: string;
  readonly updatedAt: string;
}

/** A map that its owner deleted and can still bring back. */
export interface DeletedMap {
  readonly map: MapInfo;
  readonly deletedAt: string;
}

export interface NewMap {
  readonly title: string;
  readonly goal: string;
  readonly outcomeType: OutcomeType;
}

/** The server refuses longer texts (PayloadLimits.cs, ChatService.cs and AutopilotService.cs). */
export const limits = {
  label: 200,
  text: 4000,
  message: 4000,
  runGoal: 500,
  newNodes: 200,
} as const;

/** The server refuses more rounds (AgentRuntimeOptions.cs) and higher budgets (MapService.cs). */
export const maxRunRounds = 5;
export const maxBudget = 1_000;

/** The files that the server makes of a map (ExportEndpoints.cs). Images are made in the browser. */
export type ExportFormat = 'word' | 'markdown' | 'json' | 'opml';

export interface ExportedFile {
  readonly content: Blob;
  readonly fileName: string;
}
