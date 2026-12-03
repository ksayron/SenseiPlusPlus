# Sensei++ Sky implementation

Recorded 2026-11-26. The creator explicitly requested a result maximally similar to Duolingo, with blue replacing green as the primary color. This supersedes the earlier Coastal/cobalt main-app identity. Historical UI documents remain intact and are linked from the [UI index](README.md).

The normative visual system is [DESIGN.md](../../DESIGN.md); [.impeccable/design.json](../../.impeccable/design.json) extends it with interaction, responsive metadata, and renderable component samples. Product meaning remains governed by [PRODUCT.md](../../PRODUCT.md) and its referenced requirements.

## Source ownership

| Source | Responsibility |
| --- | --- |
| `client/src/main.tsx` | Loads self-hosted Nunito Latin/Cyrillic weights, DM Mono, shared styles, and the main-app Sky override. |
| `client/src/theme/sky.css` | Sky typography, responsive shell, raised controls, navigation, path, and mentor placement. |
| `client/src/theme/palettes.ts` | Shared color registry; Sky and Sky Night keep legacy storage IDs. Other gallery palettes remain available in the registry. |
| `client/src/theme/foundation.css` | Shared base primitives and spacing; Sky overrides the relevant main-app values. |
| `client/src/components/Mentor.tsx` | Decorative original generated blue robot, empty alternative text, stable asset dimensions. |
| `client/src/assets/sensei-mentor.png` | Sensei++'s own robot image. |
| `docs/ui/sky-mentor-prompt.txt` | Generation prompt provenance, also embedded in the mentor PNG. |
| `client/public/licenses/nunito-OFL.txt` | Bundled Nunito font license. |
| `client/src/App.tsx` | Main navigation, dashboard, three-step product path, journal and evidence surfaces. |
| `client/src/learning/LearningPage.tsx` | Learning routes and hero mentor. |
| `client/src/auth/AuthGate.tsx` | Authentication intro, mentor, forms, and appearance controls. |

The standalone demo shares palette data but does not load the main application's Sky stylesheet. Its legacy composition must not be reported as the complete new main-app interface.

## Implemented character

The default appearance uses white surfaces and bright sky actions with a dark label for contrast. A deeper blue lower edge gives buttons a physical press. Rounded Nunito type, cyan selected-navigation outlines, colored line icons, violet reflection accents, yellow experience accents, and the original robot provide the chosen cheerful character. Green remains a success color.

The desktop sidebar is 248px. At intermediate widths it narrows; at 850px and below it becomes a top navigation region. Small screens stack the dashboard and hero, move the mentor above text, and use smaller circular path nodes. Exact mobile component sizes remain owned by `sky.css` during responsive refinement.

The dashboard path's actions actually navigate to learning, reflection, and experience. It does not represent verified mastery, unlocked curriculum levels, or an XP system. Character art is decorative; nearby text carries meaning. Behavioral requirements for evidence and exact-version approval continue to apply.

## Verification and evidence

Final validation passed after the last source changes: `npm run build`, `npm run lint`, 40 unit tests, and all 36 appearance/language browser tests. Browser coverage includes 1440px, 768px, and 320px widths; English/Russian; day/night; keyboard focus and dialogs; persisted appearance; drafts; label and field contrast; 200% type; and reduced motion. The initial aggregate-route timeouts were resolved by rerunning the appearance/language suites with two workers and a 60-second test timeout, without changing test source.

Browser command (from `client`):

```powershell
node node_modules/@playwright/test/cli.js test --config=playwright.ui.config.ts appearance.spec.ts language.spec.ts --workers=2 --timeout=60000
```

Fixture-based visual captures:

- [Desktop dashboard](../../.impeccable/review/desktop.png)
- [Desktop learning](../../.impeccable/review/desktop-learn.png)
- [Russian desktop](../../.impeccable/review/desktop-ru.png)
- [Phone dashboard](../../.impeccable/review/mobile.png)
- [Phone night material](../../.impeccable/review/mobile-night-material.png)
- [Tablet dashboard](../../.impeccable/review/tablet.png)

These screenshots and browser fixtures establish rendered frontend behavior under those fixtures. They do not establish live-backend acceptance, real account operation, or physical-device acceptance. Historical UI implementation evidence remains in [SPA Design Implementation](Sensei-SPA-Design-Implementation.md).

## Maintenance

### Account menu — 3 December 2026

The topbar now has one account trigger with the saved avatar, display name and
menu icon. `client/src/components/AccountMenu.tsx` extends the existing Sky
interface with a non-modal Base UI popover: Profile, night-theme switch, RU/EN
buttons, Settings and a red Sign out link. Language buttons inherit the same
interface font. Theme and locale changes preserve the current route and input.
Tab moves through controls; Escape restores trigger focus; an outside press or
second trigger press dismisses the popover.

Settings (`/settings`) contains the existing sign-in profiles and connected
applications, inside the shared workspace shell. `/connections` redirects there
while preserving query parameters and the fragment. Linking and profile-refresh
callbacks return to Settings. Existing confirmation and sign-out warnings remain.

The offline library is also embedded in Settings under the user-requested heading
`Accessability`, in both interface languages. Its Learn tab was removed. Existing
`/learn/offline` URLs redirect to `/settings#accessability` and scroll to the
section; synchronization recovery links use the new location. Offline storage,
privacy, export and removal warnings remain in the existing component. Follow-up
validation passed build, lint, 67 unit tests and the settings browser flow at all
three widths in RU/EN, with mocked APIs; desktop and phone captures were inspected.

Sign-out now exposes only server sign-out and Back to home. The separate local
device-lock button was removed at the user's request. Actions use a full-width
stack with explicit spacing; pending-work export/synchronization actions also
wrap with gaps. Existing pending-work warnings remain. Build, lint and 67 unit
tests passed; browser checks at all three widths verified RU/EN button bounds,
absence of the removed action and the logout POST followed by the sign-in screen
using mocked APIs. Desktop and phone sign-out captures were inspected.

Validation: client build, lint without warnings, 67 unit tests, 12 account-menu
browser cases, 12 existing profile/editing cases and 3 appearance/input cases
passed. Browser coverage uses mocked APIs at 1440px, 768px and 320px, both
languages and both appearances, including 200% text. The mechanical detector
reported no findings on the changed UI. Day/night desktop and phone menu renders
and Russian settings renders were inspected; final captures are in
`.impeccable/review/account-menu/`. Real provider authentication was not exercised.

Update root DESIGN.md and its sidecar together when shared tokens or component behavior change. Keep the YAML primitives normative; sidecar ramps are illustrative metadata rather than additional application colors. Record future browser results in the verification paragraph above, including any remaining failures and whether data was mocked. Preserve the older UI files as history and keep the UI index's precedence statement explicit.
