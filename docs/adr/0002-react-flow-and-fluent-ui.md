# ADR 0002: React Flow and Fluent UI for the web app

- **Status:** accepted
- **Source:** README sections 3, 11 and 12

## Context

The web app needs an interactive mind-map canvas with custom nodes (ghosts, badges, accept and reject buttons), a group chat that feels at home in the Microsoft world, and a straightforward path to a Microsoft Teams tab in phase 2.

## Decision

- **React, TypeScript and Vite** for the single-page app.
- **React Flow** (`@xyflow/react`) for the canvas.
- **`d3-hierarchy`** for automatic tree and radial layout. `elkjs` stays an option for maps with many cross-links.
- **Fluent UI React v9** (`@fluentui/react-components`) for all UI outside the canvas, and for the controls inside nodes.

## Reasons

- React has the largest ecosystem for canvas and diagram work, and Microsoft's Teams and Fluent tooling targets it first.
- React Flow nodes are ordinary React components, so ghost nodes and badges need no special rendering. Zoom, pan, minimap and selection are built in, and it performs well with hundreds of nodes.
- `d3-hierarchy` gives deterministic layouts, which makes them testable.
- Fluent UI matches Microsoft 365 and Teams, is accessible, and has light, dark and high-contrast themes. The app can become a Teams tab without a redesign.

## Alternatives considered

- **Blazor:** one language end to end, but its mind-map and canvas libraries are much less mature than React Flow, and Teams and Fluent tooling is React-first.

## Consequences

- The project uses two languages, C# and TypeScript. The contract between them (REST and SignalR messages) must be kept in step.
- React Flow doesn't do layout. We own the step from `d3-hierarchy` output to node positions, including positions set by hand.
- React Flow needs custom styling to follow the Fluent theme.
- Adding a second UI component library needs a new decision.
