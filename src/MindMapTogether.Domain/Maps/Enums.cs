namespace MindMapTogether.Domain.Maps;

/// <summary>What the user wants to end up with.</summary>
public enum OutcomeType { Free, Plan, ProductConcept, BusinessCase, Decision }

/// <summary>Stage of the mind-mapping process (README section 4).</summary>
public enum Phase { Seed, Diverge, Ground, Challenge, Converge, Shape }

public enum NodeType { Idea, Question, Risk, Evidence, Decision, Action }

/// <summary>Whether an item is really on the map (Accepted), a ghost (Proposed) or turned down (Rejected).</summary>
public enum SuggestionStatus { Accepted, Proposed, Rejected }

public enum Priority { Low, Medium, High }

/// <summary>Meaning of a cross-link, read as "from [relation] to".</summary>
public enum RelationType { RelatedTo, DependsOn, Contradicts, Supports }

public enum ActorKind { Human, Agent, System }

public enum MapRole { Viewer, Editor, Owner }

/// <summary>What happens to agent proposals during an autopilot run (README section 7).</summary>
public enum AcceptancePolicy { ReviewAtCheckpoint, AutoAcceptLowRisk }
