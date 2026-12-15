import type {
  NodeType,
  OutcomeSection,
  OutcomeType,
  Phase,
  Priority,
  Relation,
  SuggestionStatus,
} from './map/types';

const nodeTypes: Record<NodeType, string> = {
  Idea: 'Idea',
  Question: 'Question',
  Risk: 'Risk',
  Evidence: 'Evidence',
  Decision: 'Decision',
  Action: 'Action',
};

const priorities: Record<Priority, string> = { Low: 'Low', Medium: 'Medium', High: 'High' };

const relations: Record<Relation, string> = {
  RelatedTo: 'related to',
  DependsOn: 'depends on',
  Contradicts: 'contradicts',
  Supports: 'supports',
};

const phases: Record<Phase, { name: string; goal: string }> = {
  Seed: { name: 'Seed', goal: 'Capture the idea, the goal and the constraints' },
  Diverge: { name: 'Diverge', goal: 'Collect many ideas; quantity over quality' },
  Ground: { name: 'Ground', goal: 'Back ideas with evidence' },
  Challenge: { name: 'Challenge', goal: 'Find gaps, risks and contradictions' },
  Converge: { name: 'Converge', goal: 'Cluster, merge and prioritise' },
  Shape: { name: 'Shape', goal: 'Turn the map into an outcome with next steps' },
};

const outcomeTypes: Record<OutcomeType, string> = {
  Free: 'Open exploration',
  Plan: 'Plan',
  ProductConcept: 'Product concept',
  BusinessCase: 'Business case',
  Decision: 'Decision',
};

const outcomeSections: Record<OutcomeSection, string> = {
  KeyIdeas: 'Key ideas',
  Decisions: 'Decisions',
  OpenQuestions: 'Open questions and risks',
  NextSteps: 'Next steps',
};

const statuses: Record<SuggestionStatus, string> = {
  Accepted: 'Accepted',
  Proposed: 'Suggestion',
  Rejected: 'Rejected',
};

const plural = (count: number, one: string, many: string) =>
  `${String(count)} ${count === 1 ? one : many}`;

/** All UI text lives here so the app can be translated later (README section 1). */
export const strings = {
  appName: 'MindMapTogether',
  tagline: 'Mind-map an idea into something real, together with a team of AI agents.',

  nodeTypes,
  priorities,
  relations,
  phases,
  outcomeTypes,
  statuses,

  common: {
    cancel: 'Cancel',
    save: 'Save',
    close: 'Close',
    tryAgain: 'Try again',
    loading: 'Loading…',
    failed: 'Something went wrong.',
    none: 'None',
    you: 'You',
  },

  signIn: {
    signIn: 'Sign in',
    signOut: 'Sign out',
    intro: 'Sign in with your work account to open your maps.',
    starting: 'Getting ready…',
    unavailable: 'The app cannot reach its server.',
    unavailableHint: 'Check that the API is running, then try again.',
    expired: 'Your sign-in has expired. Sign in again to go on.',
  },

  maps: {
    title: 'Your maps',
    newMap: 'New map',
    empty: 'No maps yet',
    emptyHint: 'Start with one idea. The map grows from there.',
    loadFailed: 'Your maps could not be loaded.',
    changed: (when: string) => `Changed ${when}`,
    more: (title: string) => `More options for ${title}`,
    delete: 'Delete',
    deleteTitle: 'Delete this map?',
    deleteText: (title: string) =>
      `“${title}” disappears for everybody who takes part in it. Its documents are removed. You can bring back the rest within 30 days.`,
    deleted: 'Recently deleted',
    deletedHint:
      'Bring a map back within 30 days, with its nodes, chat and history. Its documents do not come back.',
    deletedWhen: (when: string) => `Deleted ${when}`,
    restore: 'Restore',
    restoreLabel: (title: string) => `Restore ${title}`,
    restoreFailed: 'The map could not be restored.',
    deleteFailed: 'The map could not be deleted.',
    createTitle: 'New map',
    topic: 'Central topic',
    topicPlaceholder: 'A few words, for example “Coffee bar for cyclists”',
    goal: 'What do you want to end up with?',
    goalPlaceholder: 'For example: a plan for the first three months',
    outcomeType: 'Kind of result',
    create: 'Create map',
    createFailed: 'The map could not be created.',
  },

  room: {
    back: 'All maps',
    loadFailed: 'This map could not be opened.',
    notFound: 'This map does not exist, or you do not take part in it.',
    rejected: (reason: string) => `That change was not possible. ${reason}`,
    phase: 'Phase',
    phaseOf: (name: string, number: number) => `Phase ${String(number)}: ${name}`,
    phaseSuggestion: (agent: string, phase: string, goal: string) =>
      `The ${agent} suggests the phase ${phase}: ${goal.charAt(0).toLowerCase()}${goal.slice(1)}.`,
    goToPhase: (phase: string) => `Go to ${phase}`,
    notNow: 'Not now',
    people: 'People on this map',
    peopleHere: (names: string) => `Here now: ${names}`,
    viewer: 'View only',
    showLeft: 'Show documents and outline',
    hideLeft: 'Hide documents and outline',
    showRight: 'Show chat and suggestions',
    hideRight: 'Hide chat and suggestions',
    status: {
      connecting: 'Connecting…',
      connected: 'Connected',
      reconnecting: 'Connection lost. Trying again; your changes are kept.',
      signedOut: 'Your sign-in has expired. Sign in again to go on.',
      refused: 'You no longer have access to this map.',
      behind: 'Missed changes could not be loaded yet. Trying again.',
    },
    tabs: {
      chat: 'Chat',
      outcome: 'Outcome',
      suggestions: 'Suggestions',
      activity: 'Activity',
    },
    suggestionCount: (count: number) => plural(count, 'open suggestion', 'open suggestions'),
  },

  /** "Let the team work": the agents go on by themselves for a few rounds. */
  runs: {
    title: 'Let the team work',
    hint: 'The agents work by themselves for a few rounds, and you review the result',
    alreadyWorking: 'The team is already working',
    noTeam: 'There are no agents on this map',
    intro:
      'The agents work on the map by themselves. You can go on as well, and stop them at any moment.',
    goal: 'What should they focus on? (optional)',
    goalPlaceholder: 'For example: what could go wrong in the first month?',
    where: 'Where',
    branchOnly: (label: string) => `Only “${label}” and what is below it`,
    wholeMap: 'The whole map',
    selectBranch: 'They work on the whole map. To choose one branch, select its node first.',
    rounds: (count: number) => `At most ${plural(count, 'round', 'rounds')}`,
    roundsHint: 'One to three agents work in every round. They stop earlier when it is enough.',
    budget: 'Budget',
    estimate: (low: string, high: string) =>
      low === high ? `Usually costs about ${high}.` : `Usually costs ${low} to ${high}.`,
    wrongBudget: (max: string) =>
      `More than 0 and at most ${max}. The owner can change that limit under the cost at the top.`,
    policy: 'Their suggestions',
    review: 'I review them at the end',
    accept: 'Accept new nodes automatically',
    acceptHint:
      'Only new ideas, questions, risks and evidence. Decisions, actions and changes to what is there still wait for you.',
    start: 'Start',
    offline: 'There is no connection now. Try again in a moment.',
    round: (number: number, count: number) => `Round ${String(number)} of ${String(count)}`,
    planning: 'planning…',
    summingUp: 'The team is ready. Summing up…',
    spent: (cost: string, budget: string) => `${cost} of ${budget}.`,
    answersLater: 'Messages are answered after this round.',
    stop: 'Stop',
    stopping: 'Stopping…',
    reviewCount: (count: number) => `Review ${plural(count, 'suggestion', 'suggestions')}`,
    acceptAll: 'Accept all',
    rejectAll: 'Reject all',
    rejectTitle: (count: number) => `Reject ${plural(count, 'suggestion', 'suggestions')}?`,
    rejectText:
      'This is only about what still waits for a decision. What was already accepted, by you or automatically, stays on the map.',
    allReviewed: 'Everything is reviewed.',
    describe: {
      nothing: 'Nothing new',
      nodes: (count: number) => plural(count, 'new node', 'new nodes'),
      risks: (count: number) => plural(count, 'risk', 'risks'),
      changes: (count: number) => plural(count, 'change', 'changes'),
      accepted: (count: number) => `${String(count)} accepted automatically`,
      rounds: (count: number) => plural(count, 'round', 'rounds'),
    },
    ends: {
      Enough: 'Stopped early: the Facilitator found that it was enough.',
      NothingNew: 'Stopped early: a round brought nothing new.',
      ManySuggestions: 'Stopped early: there was enough to review.',
      BudgetReached: 'Stopped: the budget was used up.',
      StoppedByPerson: 'Stopped by somebody on this map.',
      Failed: 'Stopped: something went wrong.',
      Interrupted: 'Stopped: the app was restarted.',
    },
    empty: 'The team has not worked by itself yet',
    emptyHint:
      'Choose “Let the team work” below the map. Here you can read afterwards what every agent did, and what it cost.',
    loadFailed: 'The runs could not be loaded.',
    name: (branch: string | null) => (branch === null ? 'The whole map' : `“${branch}”`),
    working: 'Working now:',
    roundName: (number: number) => `Round ${String(number)}`,
  },

  cost: {
    title: 'Cost of this map',
    button: (amount: string, state: string) =>
      `Cost of this map: ${amount}${state === '' ? '' : `. ${state}`}`,
    states: {
      fine: '',
      nearlyUsed: 'The budget is nearly used up.',
      used: 'The budget is used up, so the agents have stopped.',
    },
    ofBudget: (cost: string, budget: string) => `${cost} of ${budget}`,
    byAgent: 'By agent',
    byService: 'By model or service',
    documents: 'Documents',
    services: {
      'fast-model': 'Fast model',
      'reasoning-model': 'Reasoning model',
      'embedding-model': 'Making documents searchable',
      'content-understanding': 'Reading documents',
      'content-understanding-digital': 'Reading simple documents',
      search_documents: 'Searching documents',
    },
    estimated: 'Calculated from list prices; the bill can differ a little.',
    perRun: 'See the cost per run',
    onlyOwner: 'The owner of this map sets the budget.',
    budgets: 'Budgets',
    mapBudget: 'This map',
    runBudget: 'One run, at most',
    budgetHint: 'The agents stop when a budget is used up. People can always go on.',
    wrongBudget: (max: number) => `0 to ${String(max)}`,
    mine: 'Your agents this month',
    mineUsed: 'The agents do not answer you until next month.',
    ofMessage: 'What this message cost',
  },

  left: {
    documents: 'Documents',
    outline: 'Outline',
    outlineHint:
      'Enter adds a node, Tab and Shift+Tab move it in and out, Alt with the arrow keys moves it up and down, F2 renames it.',
    filters: 'Filters',
    types: 'Type',
    status: 'Status',
    agents: 'Agents',
    resetFilters: 'Show everything',
    filtersHint: 'What does not match fades into the background.',
  },

  documents: {
    title: 'Documents and links',
    document: 'Document',
    empty: 'Add documents or links, so that the agents can use them as evidence.',
    loadFailed: 'The documents could not be loaded.',
    notSetUp: 'Documents are not set up in this environment.',
    full: (max: number) => `This map has ${String(max)} documents, which is the most it can have.`,
    addFiles: 'Add files',
    fileHint: (megabytes: number) =>
      `Or drop them here. PDF, Word, PowerPoint, Markdown or text, at most ${String(megabytes)} MB.`,
    tooLarge: (megabytes: number) =>
      `This file is too large. A file can be at most ${String(megabytes)} MB.`,
    uploading: 'Uploading…',
    dismiss: (title: string) => `Dismiss ${title}`,
    link: 'Link to a web page or file',
    linkHint: 'It is read once. Choose “Read again” to get a newer version.',
    addLink: 'Add link',
    notReached: 'The server could not do this. Check your connection and try again.',
    reading: 'Reading…',
    pages: (count: number) => plural(count, 'page', 'pages'),
    slides: (count: number) => plural(count, 'slide', 'slides'),
    addedBy: (name: string) => `Added by ${name}`,
    truncated: 'This is a long document. Only the first part was read.',
    more: (title: string) => `More options for ${title}`,
    draft: 'Draft branches',
    draftFromThis: 'Draft branches from this document',
    openPage: 'Open the original page',
    download: 'Download',
    readAgain: 'Read again',
    delete: 'Delete',
    deleteTitle: 'Delete this document?',
    deleteText: (title: string) =>
      `“${title}” disappears for everybody, and the agents can no longer use it. Nodes that are based on it stay, with their quote.`,
    removed: 'This document is no longer on the map.',
    sourceRemoved: 'source removed',
    sourceImported: 'from the map that this one was imported from',
    textOnly: 'This is the text that the agents can read, without pictures and layout.',
    textFailed: 'The text could not be loaded.',
    passageGone: 'The quote of this source is no longer in the document.',
    usedPassage: 'The passage that was used',
    page: (page: number) => `Page ${String(page)}`,
    slide: (page: number) => `Slide ${String(page)}`,
    earlier: 'Show earlier text',
    later: 'Show more text',
  },

  internet: {
    label: 'Use the internet',
    hint: 'The Researcher and the Explorer can then search the internet, which costs extra. Only their search questions go out, never the map, the chat or the documents. Those questions can leave the EU, and can show what this map is about.',
    hintForOthers:
      'The agents can search the internet. Only their search questions go out. Those can leave the EU, and can show what this map is about.',
    onlyOwner: 'The owner of this map can switch it on.',
    notAvailable: 'The agents cannot search the internet in this environment.',
    isOn: 'The internet is switched on',
    isOff: 'The internet is switched off',
    /** Below a source. The text there is not a quote. */
    found: 'found on the internet, summarised by AI',
  },

  /** Whose turn it is, above the message box. */
  team: {
    waiting: 'The agents are reading along…',
    waitingForTyping: 'The agents wait until everybody has finished typing…',
    choosing: 'Choosing who answers…',
    working: (name: string, next: readonly string[]) =>
      next.length === 0 ? `${name} is working…` : `${name} is working, then ${next.join(' and ')}`,
    ready: 'The agents are ready.',
    nothingToAdd: 'The agents read along and have nothing to add.',
    free: 'Your turn: ask, add or change something.',
    yourTurn: 'Your turn:',
    questions: (count: number) => plural(count, 'question', 'questions'),
    hands: (count: number) => plural(count, 'raised hand', 'raised hands'),
    suggestions: (count: number) => plural(count, 'suggestion', 'suggestions'),
  },

  phaseCheck: {
    button: 'Next phase',
    lastButton: 'Are we done?',
    title: (phase: string) => `How far is ${phase}?`,
    done: 'Done',
    open: 'Still open',
    hint: (phase: string, goal: string) =>
      `You decide when to go on. Next is ${phase}: ${goal.charAt(0).toLowerCase()}${goal.slice(1)}.`,
    lastHint: 'This is the last phase. You can always go back to an earlier one at the top.',
    branches: (count: number) => `At least three main branches (now ${String(count)})`,
    ideas: (empty: readonly string[]) =>
      empty.length === 0
        ? 'Ideas under every main branch'
        : `Ideas under every main branch. Still empty: ${empty.join(', ')}`,
    evidence: (count: number) => `Facts with a source (now ${String(count)})`,
    risks: (count: number) => `The main risks (now ${String(count)})`,
    priorities: (count: number) => `Priorities (now on ${plural(count, 'node', 'nodes')})`,
    nextSteps: (count: number) => `Next steps in the Outcome tab (now ${String(count)})`,
    owners: (incomplete: number) =>
      incomplete === 0
        ? 'An owner and a date for every next step'
        : `An owner and a date for every next step. Still missing for ${String(incomplete)}`,
    questions: (count: number) =>
      count === 0
        ? 'All questions are answered'
        : `${plural(count, 'question', 'questions')} still open`,
    suggestions: (count: number) =>
      count === 0
        ? 'All suggestions are reviewed'
        : `${plural(count, 'suggestion', 'suggestions')} still to review`,
  },

  canvas: {
    label: 'Mind map',
    help: 'Enter adds a sibling, Tab a child, F2 edits, Control and Enter opens the details, Space folds, Delete removes, and the arrow keys move around. Escape clears the selection.',
    selected: (label: string, type: string, status: string) => `${label}, ${type}, ${status}`,
    nothingSelected: 'Nothing selected',
    addNode: 'Add node',
    undo: 'Undo',
    redo: 'Redo',
    autoLayout: 'Put everything back in its automatic place',
    layout: 'Layout',
    layoutHint: 'How the map is drawn, for everybody on it',
    layouts: {
      Balanced: 'Balanced: left and right',
      Right: 'To the right',
      Down: 'Top down',
      Radial: 'Around the centre',
    },
    changeLayoutTitle: 'Change the layout?',
    changeLayoutText:
      'Nodes that somebody placed by hand go back to automatic places, for everybody on the map.',
    changeLayout: 'Change layout',
    layoutFailed: 'The layout could not be changed.',
    focus: 'Focus on this branch',
    focusHint: 'Select a node first',
    leaveFocus: 'Show the whole map',
    autopilot: 'Let the team work',
    newNodePlaceholder: 'Type an idea…',
    editLabel: 'Text of the node',
    accept: 'Accept',
    reject: 'Reject',
    edit: 'Edit and accept',
    details: 'Details',
    suggestedBy: (name: string) => `Suggested by ${name}`,
    expand: (count: number) => `Show ${plural(count, 'hidden node', 'hidden nodes')}`,
    collapse: 'Fold this branch',
    sources: (count: number) => plural(count, 'source', 'sources'),
    risks: (count: number) => plural(count, 'risk below this', 'risks below this'),
    messages: (count: number) => `${plural(count, 'chat message', 'chat messages')} about this`,
    changes: (count: number) => plural(count, 'proposed change', 'proposed changes'),
    link: 'Drag to another node to link them',
    linkTitle: 'How are these related?',
    linkSelected: (from: string, relation: string, to: string) => `${from} ${relation} ${to}`,
    deleteLink: 'Remove link',
    minimap: 'Overview of the map',
    zoomIn: 'Zoom in',
    zoomOut: 'Zoom out',
    fit: 'Show everything',
    branchColors: 'Colour each main branch',
  },
  search: {
    open: 'Search the map (Ctrl+F)',
    label: 'Search the map',
    placeholder: 'Search the map…',
    none: 'No matches',
    count: (index: number, count: number) => `${String(index)} of ${String(count)}`,
    next: 'Next match (Enter)',
    previous: 'Previous match (Shift+Enter)',
  },
  tags: {
    title: 'Tags',
    add: 'Add a tag…',
    create: (tag: string) => `Add “${tag}”`,
    typeOne: 'Type a new tag',
    label: (tags: string) => `Tags: ${tags}`,
  },
  present: {
    start: 'Present the map',
    label: 'Presentation',
    title: 'Title',
    hint: 'Arrow keys, Space or Page Down go on; Escape stops.',
    previous: 'Previous slide',
    next: 'Next slide',
    stop: 'Stop presenting',
    count: (slide: number, count: number) => `${String(slide)} / ${String(count)}`,
  },

  details: {
    title: 'Details',
    text: 'Explanation',
    textPlaceholder: 'Add an explanation…',
    noText: 'No explanation yet.',
    addText: 'Add',
    editText: 'Edit',
    markdownHint: 'Markdown works here: **bold**, *italic*, lists and links.',
    type: 'Type',
    priority: 'Priority',
    noPriority: 'Not set',
    sources: 'Sources',
    noSources: 'No sources yet.',
    history: 'History',
    historyFailed: 'The history could not be loaded.',
    createdBy: (name: string) => `Created by ${name}`,
    ask: 'Ask an agent about this',
    askAbout: (label: string) => `what do you think about “${label}”?`,
    tooLong: (max: number) => `At most ${String(max)} characters.`,
  },

  tasks: {
    title: 'Task',
    done: 'Done',
    doneLabel: (label: string) => `Done: ${label}`,
    owner: 'Owner',
    ownerPlaceholder: 'Who does it?',
    due: 'Due',
    late: (date: string) => `Late: ${date}`,
    progress: (done: number, total: number) => `${String(done)} of ${String(total)} done`,
  },

  playback: {
    open: 'Play back the history',
    title: 'History playback',
    play: 'Play',
    pause: 'Pause',
    slider: 'Moment in the history',
    step: (step: number, total: number) => `Step ${String(step)} of ${String(total)}`,
    start: 'How the map started',
    speed: 'Speed',
    times: (speed: number) => `${String(speed)}×`,
    close: 'Back to now',
    loading: 'Loading the history…',
    unavailable: 'The history of this map cannot be played back.',
  },

  paste: {
    added: (count: number, parent: string) => `${String(count)} items added below “${parent}”.`,
    tooMany: (count: number) =>
      `This list has ${String(count)} lines. You can paste at most 200 lines at once.`,
    notOnSuggestion: 'Accept the suggestion first, then paste the list below it.',
  },

  history: {
    AddNode: 'added this',
    UpdateNode: 'changed the text or type',
    MoveNode: 'moved this',
    SetNodePosition: 'changed the place on the canvas',
    DeleteNode: 'deleted this',
    AddEdge: 'added a link',
    DeleteEdge: 'removed a link',
    MergeNodes: 'merged this with other nodes',
    SetPriority: 'changed the priority',
    AcceptSuggestion: 'accepted this',
    RejectSuggestion: 'rejected this',
    AcceptRun: 'accepted this with the rest of a run',
    RejectRun: 'rejected this with the rest of a run',
    SetPhase: 'changed the phase',
    UpdateOutcome: 'updated the outcome',
    SetOutcomeItem: 'changed the outcome',
    RemoveOutcomeItem: 'took something out of the outcome',
    Undo: 'undid an earlier change',
    AddNodes: 'added a list',
    SetTask: 'changed the task',
    proposed: 'suggested this',
  },

  chat: {
    label: 'Group chat',
    empty: 'Start the conversation',
    emptyHint: 'Everybody on this map reads along. Write @ to ask a person or an agent something.',
    placeholder: 'Write a message, @ to mention',
    send: 'Send',
    sending: 'Sending…',
    notSent: 'Not sent.',
    discard: 'Discard',
    older: 'Show older messages',
    agentsNeedEditor: 'The agents only answer people who can edit this map.',
    thinking: (name: string) => `${name} is thinking…`,
    writing: 'is writing…',
    letSpeak: 'Let them speak',
    goAhead: (name: string) => `@${name} go ahead.`,
    questions: 'Questions for you',
    yourAnswer: 'Your answer',
    sendAnswers: (count: number) => (count === 1 ? 'Send answer' : 'Send answers'),
    typing: (names: readonly string[]) =>
      names.length === 1
        ? `${names[0] ?? ''} is typing…`
        : names.length === 2
          ? `${names.join(' and ')} are typing…`
          : 'Several people are typing…',
    summary: 'Summary',
    checkpoint: 'Checkpoint',
    raisedHand: (name: string, about: string | null) =>
      about === null ? `${name} raised a hand` : `${name} raised a hand about “${about}”`,
    acceptAll: (count: number) =>
      count === 1 ? 'Accept the suggestion' : `Accept all ${String(count)} suggestions`,
    linkedNodes: 'Nodes in this message',
    linkSelected: (label: string) => `Link “${label}”`,
    removeLink: (label: string) => `Remove the link to “${label}”`,
    mentions: 'People and agents',
  },

  outcome: {
    emptyHint:
      'The Builder collects the result here as soon as there is enough on the map. You can also write it yourself.',
    updated: (when: string) => `Updated ${when}`,
    nothing: 'Nothing yet.',
    summary: 'Summary',
    editSummary: 'Edit the summary',
    summaryHint:
      'The Builder leaves your text as it is. Clear it to let the Builder write it again.',
    sections: outcomeSections,
    add: {
      KeyIdeas: 'Add a key idea',
      Decisions: 'Add a decision',
      OpenQuestions: 'Add a question or risk',
      NextSteps: 'Add a next step',
    },
    edit: (item: string) => `Edit “${item}”`,
    remove: (item: string) => `Remove “${item}”`,
    show: (label: string) => `Show “${label}” on the map`,
    editedBy: (name: string) => `Edited by ${name}`,
    due: (date: string) => `due ${date}`,
    itemHint: 'The Builder leaves what you write as it is.',
    fields: {
      text: 'Text',
      detail: {
        KeyIdeas: 'Explanation',
        Decisions: 'Reason',
        OpenQuestions: 'Answer or solution',
      },
      owner: 'Owner',
      dueDate: 'Due date',
    },
  },

  suggestions: {
    empty: 'Nothing to review',
    emptyHint: 'Suggestions of the agents wait here until you accept or reject them.',
    nothingMatches: 'No suggestions of this agent or run.',
    agent: 'Agent',
    run: 'Run',
    allAgents: 'All agents',
    allRuns: 'All runs',
    runName: (number: number, agents: string) => `Run ${String(number)} · ${agents}`,
    acceptRun: 'Accept all of this run',
    rejectRun: 'Reject all of this run',
    show: 'Show on the map',
    unknownNode: 'a removed node',
    describe: {
      node: (type: string, parent: string) => `New ${type.toLowerCase()} under “${parent}”`,
      link: (from: string, relation: string, to: string) => `“${from}” ${relation} “${to}”`,
      rename: (from: string, to: string) => `Rename “${from}” to “${to}”`,
      update: (label: string) => `Change the details of “${label}”`,
      retype: (label: string, type: string) => `Make “${label}” a ${type.toLowerCase()}`,
      move: (label: string, parent: string) => `Move “${label}” to “${parent}”`,
      delete: (label: string) => `Delete “${label}”`,
      deleteLink: 'Remove a link',
      merge: (labels: string, label: string) => `Merge ${labels} into “${label}”`,
      priority: (label: string, priority: string) =>
        `Set the priority of “${label}” to ${priority.toLowerCase()}`,
      clearPriority: (label: string) => `Clear the priority of “${label}”`,
      other: 'Another change',
    },
  },

  /** Files of a map to take away, and a new map from such a file. */
  exports: {
    menu: 'Export',
    hint: 'Only what was accepted. Open suggestions are left out.',
    busy: 'Making the file…',
    report: 'Report',
    word: 'Word document',
    markdown: 'Markdown',
    image: 'Image of the map',
    png: 'PNG',
    svg: 'SVG',
    otherTools: 'For other tools',
    json: 'Map file (JSON), to import again',
    opml: 'Outline (OPML)',
    failed: 'The file could not be made. Try again in a moment.',
    imageFailed: 'The image of the map could not be made, so the report is without it.',
    needsServer: 'This needs the server. In the demo, only the images work.',
    import: 'Import a map',
    importHint: 'Start a new map from a map file (JSON) that was exported from MindMapTogether.',
    importing: 'Importing…',
    importFailed: (reason: string) => `This map could not be imported. ${reason}`,
    importNotReached: 'The server could not be reached. Try again in a moment.',
  },
} as const;
