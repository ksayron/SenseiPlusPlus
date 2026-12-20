# Sensei++ academic demo

Use a Personal learner with published reading materials. For the Work section, use a separate assigned project with an existing report. For the editor section, use an Editor account and a demo catalogue with the Messaging chapter. Keep sample publications in the demo database.

## Walkthrough

1. **Home and reading.** Open a partially read lesson, move to a later block, then return through Home. Follow the chapter link to practice. Show the difference between reading progress, a local self-check and a server-graded exercise.
2. **Practice.** Filter the catalogue by subject and progress. Open RabbitMQ, change a route, wait for the server save indicator and reload. Test both interruption points. In the refund simulator, compare the duplicate credit with an atomic ID and amount write. Run the simulation, then submit. Open the saved answer and return to the catalogue with the filters intact.
3. **Results and profile.** Inspect the before and after percentages, the number of unaided results and the link to the assessed concept. A repeat replaces the previous result for that exercise. The estimate uses the latest result in each of up to 20 recent exercise groups. Weights are 1 without help, 0.5 after a hint and 0.25 after seeing the reference. A single correct answer can show 100% with little evidence. The UI flags fewer than two unaided results as preliminary. Reading and work experience are separate.
4. **Sandbox.** Open the cached web API example. Run the load test, inspect a failed request and increase the database replicas. Repeat the same load and compare the results. Save a named copy and reopen it. The diagram stays on this device under the current account and has no grade.
5. **Work.** Open a project, choose a repository and inspect assigned issues. Switch to a report and return to the issue list. Explain which reports have a review and which are HOTFIX or have restricted detail. Use an existing report if GitLab or the model provider is offline.
6. **Local agent.** In a prepared staged-code check, navigate to an unresolved finding, save the resolution, then reopen it. Jump to the first unanswered question. Show the report destination and delivery state. A local draft or pending transfer is distinct from a received report.
7. **Admin.** Find an exercise by either title or by chapter. Duplicate it, change an action dependency and try two orders in the learner preview. Compare languages and save the draft. For an existing published item, switch between the draft and the published revision. Publishing in the demo database makes the new revision available to new attempts. Existing attempts keep their saved revision.

## Rehearsal

Use [the connected practice setup](46-practice-scenarios.md#run-locally) with the local runner image and a separate test database. The connected browser suite exercises RabbitMQ, C# dependency lifetimes and HTTP retries, plus the bilingual RabbitMQ builder. If the compiler is unavailable during the presentation, use RabbitMQ or HTTP retries. Keep the interview archive read-only. No interview session is required for this walkthrough.
