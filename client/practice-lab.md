# Practice Lab · RabbitMQ

Local experiment only. No credentials, database, persistent progress or real messages.
Reloading the page resets the simulation. This is not part of the normal client build.

From client/ after the usual dependency restore, in separate terminals:

1. dotnet run --project ../backend/tools/PracticeLab --no-launch-profile
2. node node_modules/vite/bin/vite.js --config vite.lab.config.ts
3. Open http://127.0.0.1:52790/practice-lab.html

The frontend proxies only /simulate to the loopback simulator at port 52791.
Click an output then an input, or edit the connection list. Drag nodes or use arrow
keys when focused. A change to rules or wires invalidates the previous trace; moving
a node only changes the layout. Submit runs three deterministic cases with no
effect on Sensei grades. Select a case to reproduce it. The event list is filtered
by operation; the timeline traverses all messages.

Verification:

- dotnet run --project ../backend/tools/PracticeLab --no-launch-profile -- --self-test
- node practice-lab-smoke.mjs (both servers running, Edge installed; optional LAB_SCREENSHOTS directory)
