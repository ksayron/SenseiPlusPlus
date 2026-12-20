# System design sandbox

Open **Practice → Sandbox** at `/practice/sandbox` in the main Personal web client. The sandbox runs in the browser independently of the standalone RabbitMQ lab. No practice run, evidence, external traffic or grades are created. The simulation parameters are illustrative.

## First experiment

1. Open **Cached web API** from the blank canvas or the **Designs** menu. Examples replace the current board. Undo restores the previous board during this session.
2. Select **Load test** and leave **Read**, **Steady**, 100 requests per second and 5 seconds selected. Run the test.
3. The two services split 500 requests. Of those, 169 miss the cache. The database rejects 21 because of its 30 requests per second limit. Select **First failure** and step backward through the packet trace.
4. Select the SQL database, set **Replicas** to 2 and repeat the same test. The delivered count rises from 479 to 500. The prior result appears beside the new one. Switch the operation to **Write** to bypass the cache.

## Editing

Drag a library item to a position or click it to place it. Connect an output to an input, drag an output into empty space to choose the next component, or select a component and add a destination in its properties. Multiple destinations can share one output. Select a line to change its label, accepted packet type, delay, failure rate, retries or availability. Protocol labels are annotations.

Shift-drag selects an area. Ctrl/Cmd+A selects all. Copy and paste use a sandbox-local clipboard. Ctrl/Cmd+D duplicates a selection with its internal connections. Delete removes selected components and incident connections. Ctrl/Cmd+Z and Ctrl/Cmd+Shift+Z undo and redo. Use 1 to fit, + and - to zoom, and **Find on canvas** to center an individual component. Ctrl/Cmd+Enter runs the current input when focus is outside a field.

The most recent board autosaves under the current account ID in this browser. Export a board or selection as JSON for backups or reuse. **Open JSON** replaces the board. **Insert from JSON** merges a copy with fresh IDs. The input queue, experiment results and undo history stay in memory. Other people with access to this browser profile can access local files and storage. Keep secrets out of diagrams.

## Reading the simulation

- A stable time-ordered scheduler delivers requests to shared nodes in arrival order. Playback steps through the recorded events. Times are simulated milliseconds. Node and link counts summarize the complete run. The bars group delivered and failed requests by their start second.
- Normal components enforce a fixed one-second capacity window multiplied by replica count. Brokers and queues instead drain a bounded FIFO at that combined rate. Replicas scale capacity. Explicit replica nodes represent separate hops.
- Caches and CDNs use a deterministic hit percentage. Writes bypass them. The simulator does not store values, compute eviction or track consistency. Per-key routing maps the generated key modulo the number of eligible destinations.
- Handler rules match in list order. Connection filters run before destination selection. Healthy and first-available routing exclude offline links and components. Retries cover link failures only. The retry delay and failed attempt latency both count.
- A request succeeds when every dispatched branch reaches a successful endpoint. Its latency ends at the slowest branch, including queued work. p50 and p95 use successful requests only. A loop stops that branch. These are modeled delivery times, not HTTP round trips or measured infrastructure performance.
- The editor supports 250 components and 1,500 links. Load tests accept 1–500 requests per second over 1–10 seconds. A spike triples the middle second. A burst sends the full volume at once. The simulation stops at a safety budget of 60,000 scheduled visits or trace events and suppresses partial totals.

## Interaction references

The editor adapts [n8n port wiring](https://docs.n8n.io/workflows/components/connections/) and [keyboard controls](https://docs.n8n.io/keyboard-shortcuts/), [Factorio's reusable selections](https://wiki.factorio.com/Blueprint), [sysdojo's component categories](https://learnsystem.design/build/) and [System Designer's repeatable load comparison](https://systemdesigner.io/).

## Checks from client/

- `npm test`
- `npm run build`
- `npm run test:ui -- practice-recovery.spec.ts -g Sandbox` uses mocked account and practice responses.

