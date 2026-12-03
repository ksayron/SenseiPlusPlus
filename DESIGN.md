---
name: Sensei++ Sky
description: Cheerful sky-blue learning with a tactile interface and a personal robot mentor.
colors:
  primary: "#1cb0f6"
  primary-label: "#07364d"
  primary-hover: "#40bdf7"
  primary-edge: "#1293ce"
  link: "#007dab"
  sky-outline: "#87d8ff"
  sky-surface: "#ddf4ff"
  canvas: "#ffffff"
  ink: "#33454e"
  secondary-ink: "#465c67"
  muted-ink: "#62747e"
  muted-surface: "#f7f9fa"
  border: "#e2e8eb"
  secondary-surface: "#f1f4f5"
  violet-surface: "#f1e8ff"
  violet-ink: "#7943b5"
  path-violet: "#cba5fa"
  path-violet-ink: "#4b2479"
  path-yellow: "#ffd447"
  path-yellow-ink: "#654a00"
  guidance-surface: "#fff5cf"
  guidance-ink: "#795000"
  success-surface: "#e7f6d4"
  success-ink: "#38631a"
  error-surface: "#ffe5e6"
  error-ink: "#b52b36"
typography:
  headline:
    fontFamily: "Nunito, Segoe UI, sans-serif"
    fontSize: "clamp(1.75rem, 2.5vw, 2.1rem)"
    fontWeight: 800
    letterSpacing: "-0.025em"
  title:
    fontFamily: "Nunito, Segoe UI, sans-serif"
    fontSize: "1.125rem"
    fontWeight: 800
    letterSpacing: "-0.02em"
  body:
    fontFamily: "Nunito, Segoe UI, sans-serif"
    fontSize: "1rem"
    fontWeight: 400
    lineHeight: 1.6
  label:
    fontFamily: "Nunito, Segoe UI, sans-serif"
    fontSize: ".875rem"
    fontWeight: 800
    letterSpacing: ".045em"
  code:
    fontFamily: "DM Mono, Consolas, monospace"
    fontSize: ".875rem"
    fontWeight: 400
    lineHeight: 1.8
rounded:
  control: "14px"
  field: "12px"
  card: "16px"
  panel: "20px"
spacing:
  1: ".25rem"
  2: ".5rem"
  3: ".75rem"
  4: "1rem"
  5: "1.25rem"
  6: "1.5rem"
  8: "2rem"
  10: "2.5rem"
  12: "3rem"
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.primary-label}"
    typography: "{typography.label}"
    rounded: "{rounded.control}"
    padding: "11px 20px"
    height: "48px"
  button-primary-hover:
    backgroundColor: "{colors.primary-hover}"
    textColor: "{colors.primary-label}"
  button-secondary:
    backgroundColor: "{colors.canvas}"
    textColor: "{colors.link}"
    rounded: "{rounded.control}"
    height: "44px"
  field:
    backgroundColor: "{colors.muted-surface}"
    textColor: "{colors.ink}"
    rounded: "{rounded.field}"
    height: "48px"
  navigation-selected:
    backgroundColor: "{colors.sky-surface}"
    textColor: "{colors.link}"
    rounded: "{rounded.control}"
    height: "54px"
  tag:
    backgroundColor: "{colors.secondary-surface}"
    textColor: "{colors.secondary-ink}"
    rounded: "{rounded.control}"
    padding: "4px 8px"
  panel:
    backgroundColor: "{colors.canvas}"
    textColor: "{colors.ink}"
    rounded: "{rounded.panel}"
  path-node:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.primary-label}"
    width: "76px"
    height: "68px"
---

# Design System: Sensei++ Sky

## Overview

**Creative North Star: "A cheerful sky-blue learning companion"**

Sensei++ uses the creator's explicit Duolingo reference: a white learning canvas, rounded bold typography, outlined navigation, tactile raised controls, and friendly character moments. Sky blue replaces green as the primary brand color. The robot mentor is Sensei++'s own generated asset, rather than a copied Duolingo character or logo.

The interface makes study and reflection approachable while preserving the product's factual distinctions. Encouraging visual language must not imply that a navigation step proves competence or that model feedback approves an experience claim. This system describes the main web application; the standalone component gallery retains its earlier composition.

**Key Characteristics:**
- White canvas and bright sky-blue actions.
- Rounded Nunito text in Latin and Cyrillic.
- Solid raised edges that respond to a press.
- Colorful outlined navigation and an original blue robot mentor.
- Honest, distinct learning and experience states.

This document supersedes the historical Coastal and cobalt identity for new main-app work. Product scope remains governed by [PRODUCT.md](PRODUCT.md) and its source requirements. Token primitives above are normative for the default Sky appearance; the live dark palette is owned by `client/src/theme/palettes.ts` and dark structural overrides by `client/src/theme/sky.css`.

## Colors

### Primary

Sky Blue marks primary actions and the learning path entry. Deep Sky Label supplies readable text on those bright controls; the deeper edge gives their solid physical base. Clear Sky Link is the darker blue for links and navigation text. Pale Sky and Sky Outline pair a tinted surface with a visible cyan selection boundary.

**The Blue Brand Rule.** Sky blue identifies primary actions; green identifies semantic success rather than the product brand.

### Secondary

Soft Violet identifies reflection accents. The brighter violet path node uses its dedicated deep label. Sunny Yellow identifies the experience path node; warm guidance surfaces support prompts and explanation. These colors support the blue identity rather than competing primary actions.

### Neutral

White is both canvas and card background. Slate Ink carries reading text; Secondary Ink and Muted Ink carry supporting hierarchy. Pale neutral surfaces separate fields and secondary elements. Light borders define panels without ambient card shadows.

Success and error each have paired ink and surface roles. Preserve their semantic meaning across Sky and Sky Night, even when the actual palette changes.

## Typography

Nunito is both display and body face, self-hosted with Latin and Cyrillic weights (400, 600, 700, 800). Segoe UI and sans-serif are fallbacks. DM Mono, with Consolas and monospace fallbacks, is reserved for code.

Headlines use the responsive headline token; panel titles use the title role. Body copy uses the body role, with smaller supporting text where the implementation already establishes it. Action labels are bold and uppercase; navigation uses a slightly tighter tracking than primary buttons. Code blocks use the code role and keep left alignment.

**The Readable Action Rule.** Use the paired dark primary label on the bright blue action surface; do not replace it with white text merely to match the visual reference.

## Layout

The desktop shell has a white left sidebar (248px) and a flexible main column. Content is centered within a maximum width (1160px), with generous desktop frame padding (32px 36px 56px). The dashboard divides into a main path and supporting panels, with a gap (24px). This dashboard composition is a surface pattern, not a required layout for every screen.

Between 851px and 1100px the sidebar narrows to 210px and the dashboard becomes one column. At 850px and below the sidebar becomes a top region with collapsible navigation and the main frame becomes a single column. At 650px and below frame padding contracts to 24px 16px 40px, hero imagery moves above copy, and the path nodes shrink to 62px by 58px. Keep these behaviors aligned with the owning stylesheet as mobile refinement continues.

Spacing follows the inherited quarter-rem scale in the frontmatter, with component-specific values retained where the code uses them. Controls and long labels may grow vertically instead of clipping. Focus indicators are visible around interactive controls (2px outline, 3px offset).

## Elevation & Depth

Depth is structural: buttons sit on solid colored lower edges, then move down under a press. The primary raised edge is 4px; secondary controls use a quieter 2px edge. Circular path nodes use a 7px edge with a faint inset highlight, then compress under interaction. Cards are predominantly outlined rather than floating on ambient shadows. Overlays retain the shared modal shadow treatment.

**The Pressable Edge Rule.** Preserve the raised edge and the corresponding pressed translation together; a static offset alone does not communicate the implemented interaction.

Short control transitions are functional (100–120ms). Preserve the shared reduced-motion handling instead of adding continuous celebratory motion.

## Shapes

Controls use gently rounded corners from the control token; fields use the smaller field token. Panels use the larger panel token, while learning cards use the intermediate card token. Repeated two-pixel borders define panels, fields, active navigation, and dialog frames. Circular path nodes are the intentional contrasting silhouette.

## Components

### Buttons

Primary buttons are bold and tactile: sky surface, deep label, control radius, solid lower edge, and a short physical press. Hover uses the explicit opaque hover color. Secondary and outline buttons use white surfaces, neutral borders, link-colored labels, and a smaller raised edge. Ghost buttons keep strong labels without the primary filled treatment. Preserve keyboard focus and disabled behavior from the shared control implementation.

### Inputs / Fields

Fields use pale neutral fills, two-pixel borders, and the field radius. Their minimum height matches the primary control height; textareas have more vertical room. Focus changes the border to the theme ring color and keeps the shared visible outline. Validation messages must keep textual meaning alongside semantic color.

### Navigation

Desktop navigation uses large colored line icons, uppercase bold labels, and a rounded hit area. The selected item has a pale sky fill, cyan outline, and darker blue text. Selection is conveyed by shape and boundary as well as color. Mobile navigation is collapsible and keeps comfortable touch targets.

### Chips

Topic and metadata tags use a quiet secondary surface, supporting ink, compact padding, and the control radius. A static tag is not an interactive filter: apply hover, press, and focus treatments only when it is actually a control.

### Cards / Containers

Panels are white with a two-pixel neutral border and the panel radius. Panel headers use bold title text and restrained text actions. Learning cards use the smaller card radius and a thicker bottom border; hover or keyboard focus highlights them with the sky outline and pale sky surface. Dialogs preserve the same rounded outlined language.

### Learning Path

The dashboard's three circular nodes lead to learning, reflection, and experience. A neutral vertical connector and alternating offsets make the route playful. The nodes are navigation links through the product workflow, not assessed mastery levels, locked prerequisites, an XP track, or a completion claim.

### Mentor

The blue robot in `client/src/assets/sensei-mentor.png` appears in the sidebar, dashboard, learning hero, and authentication intro. The shared Mentor component marks the image decorative with an empty alternative text; nearby text carries instructions. Preserve its aspect ratio and avoid adding essential meaning solely through the image.

## Do's and Don'ts

### Do:
- **Do** use sky blue for primary actions and keep success green semantic.
- **Do** preserve the dark primary label and visible keyboard focus.
- **Do** use Nunito for Latin and Cyrillic interface copy and DM Mono for code.
- **Do** pair raised controls with their short pressed state.
- **Do** label learning and experience status according to actual stored evidence.

### Don't:
- **Don't** restore the superseded Coastal/cobalt identity as the main-app baseline.
- **Don't** treat the dashboard path as verified progression or invent XP, streaks, or rankings.
- **Don't** copy Duolingo's logo or character in place of Sensei++'s own mentor.
- **Don't** convey required instructions only through decorative artwork or color.
