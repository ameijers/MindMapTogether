# ADR 0008: Documents, links and search

- **Status:** accepted
- **Source:** README sections 8, 12 and 15

## Context

The Researcher needs something to look in. People add files and links to a map; the agents may only use what is on that map. Azure has several ways to read and search documents, with very different fixed costs.

## Decision

**1. Azure AI Search in the tier that is paid per use.** Basic costs about €67 a month, also when nobody uses it. The serverless tier stops computing ten minutes after the last question. You can't switch a service between tiers: another tier means a new service, for which every document is read again.

**2. One index for all maps, filled by our app.** Every passage has a `tenantId`, `mapId` and `documentId`, and every question filters on the first two. Because the app fills the index, the search service needs no identity and no rights to our files and models. Questions match on words and on meaning together.

**3. The search API directly, not a Foundry IQ knowledge base on top of it.** That layer chooses between sources and rewrites questions. With one source per map it only adds cost. It stays possible behind `IKnowledgeService`.

**4. Content Understanding reads PDF, Word and PowerPoint** with `prebuilt-layout`, which gives Markdown with page numbers and tables, also for scans. Markdown, text and web pages need no service. Pictures, charts and speaker notes aren't read. For slides the service gives no numbers and skips the ones without text, so we take the numbers from the file itself, and show none when the two don't agree.

**5. Our own code cuts the text into passages,** at headings and never over the end of a page. So the page number of a source is always right, and the preview can mark exactly the passage that an agent used.

**6. A link is read once and then treated like a document.** What the agents know is then what people can check, and it doesn't change unnoticed. "Read again" replaces it.

**7. The agents don't search the web by themselves.** With the web search of Foundry, questions can leave the Azure compliance boundary, while our data stays in the EU (README section 15). `WebResearchEnabled` stays off and isn't shown. *Replaced by [ADR 0009](0009-internet-as-a-source.md): the owner of a map can allow it.*

**8. Reading runs in the background in the API,** like the agents ([ADR 0006](0006-agent-runtime.md)). The status is stored, so after a restart the work goes on when somebody opens the map.

### Links

The server visits an address that somebody else chose. It must not become a way into our network:

- Only `http` and `https` on their normal ports, at most 5 redirects, and limits on time and size.
- Only public addresses. This is checked when the connection is made, on the address that is really used, and again for every redirect. A name that points somewhere else a moment later doesn't help.
- Azure's own addresses (`169.254.169.254` and `168.63.129.16`) are blocked. The first one gives tokens to the app.
- Nothing about the user goes along: no cookies, sign-in or token.

### Preview

The preview shows the extracted text as Markdown, without HTML and images. The original file only comes as a download. A file from somebody else never opens as a page of our site.

## Alternatives considered

- **Cosmos DB vector search:** no extra service, but it would put the passages in the database of the maps, and we would have to build the combination with words ourselves.
- **An indexer of Azure AI Search:** does the reading and cutting for us, but needs rights to our storage and models, and gives less control over page numbers and deletion.
- **Showing the original PDF:** closer to what people know, but a different viewer for each type, and a larger risk.

## Consequences

- Between two questions with a long pause, the first one can take longer, because the search service has to start.
- Deleting a document removes the file, the text and the passages. A node keeps its short quote and gets the mark "source removed". Storage keeps deleted files for 7 more days.
- The limits (25 MB, 300 pages, 20 documents per map) are in `Documents`. They also limit the cost: reading one document costs at most about €1.40.
- The pages and tokens are stored as usage, so that build step 8 can show what they cost.
- Links that need a sign-in or JavaScript can't be read. The app says so.
