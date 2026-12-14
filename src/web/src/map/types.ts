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
  readonly webResearchEnabled: boolean;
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

export interface MapSettingsChange {
  readonly mapId: string;
  readonly webResearchEnabled: boolean;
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
  readonly settings: {
    readonly enabledAgents: readonly string[];
    /** Whether the agents may search the internet for this map. */
    readonly webResearchEnabled: boolean;
  };
  readonly createdAt: string;
  readonly updatedAt: string;
}

export interface NewMap {
  readonly title: string;
  readonly goal: string;
  readonly outcomeType: OutcomeType;
}

/** The server refuses longer texts (PayloadLimits.cs and ChatService.cs). */
export const limits = { label: 200, text: 4000, message: 4000 } as const;
