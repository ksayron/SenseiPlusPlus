import { useState } from 'react'
import { ArrowLeft, ArrowRight, Check, ChevronRight, FlaskConical, Lightbulb } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Badge } from '@/components/ui/badge'
import { Textarea } from '@/components/ui/textarea'
import { Input } from '@/components/ui/input'
import { Dialog, DialogTrigger, DialogContent, DialogHeader, DialogTitle, DialogDescription, DialogFooter, DialogClose } from '@/components/ui/dialog'
import { Accordion, AccordionItem, AccordionTrigger, AccordionContent } from '@/components/ui/accordion'
import { Switch } from '@/components/ui/switch'
import { Progress } from '@/components/ui/progress'
import { Alert, AlertTitle, AlertDescription } from '@/components/ui/alert'
import { ThemePicker } from './ThemePicker'
import { applyTheme, loadTheme, persistTheme, resolveTheme, themes, type ThemeId } from './themes'

function GuidanceDialog({ onHint }: { onHint: () => void }) {
  return <Dialog><DialogTrigger render={<Button variant="outline" />}><Lightbulb size={16} /> Get a hint</DialogTrigger>
    <DialogContent><DialogHeader><p className="demo-eyebrow">A little direction</p><DialogTitle>Follow the failure boundary.</DialogTitle><DialogDescription>This is curated sample guidance. Opening it marks your next response as assisted.</DialogDescription></DialogHeader>
      <div className="demo-hint"><Lightbulb /><p>Imagine the invoice exists, but the completion marker does not. Walk through the same handler a second time. Which operation needs its own guarantee?</p></div>
      <p>Consider a unique order identifier at the side-effect boundary, or a transaction where both operations can share one.</p>
      <DialogFooter><DialogClose render={<Button onClick={onHint} />}>Use this hint <ArrowRight size={16} /></DialogClose></DialogFooter>
    </DialogContent></Dialog>
}

function Gallery({ themeId }: { themeId: ThemeId }) {
  const [selected, setSelected] = useState(false)
  const palette = (themes.find((theme) => theme.id === themeId) ?? themes[0]).tokens
  return <div className="demo-gallery"><div className="demo-heading"><div><p className="demo-eyebrow">The shared foundations</p><h1>A little kit. A coherent campus.</h1><p>Working components, with room for real content and honest states.</p></div><Badge variant="outline">shadcn/ui + Base UI</Badge></div>
    <div className="demo-gallery-grid"><section><p className="demo-eyebrow">01 / Actions</p><h2>One clear next step.</h2><div className="demo-gallery-row"><Button onClick={() => setSelected(!selected)}>{selected ? <><Check /> Selected</> : <>Continue <ArrowRight /></>}</Button><Button variant="outline">Secondary</Button><Button variant="ghost">Quiet action</Button><Button disabled>Unavailable</Button></div><p>The palette’s primary accent holds the next action. Keyboard focus remains visible.</p></section>
    <section><p className="demo-eyebrow">02 / Meaningful states</p><h2>Labels carry the meaning.</h2><div className="demo-gallery-row"><Badge variant="secondary">Untested</Badge><Badge variant="secondary" className="demo-status-success">Saved</Badge><Badge variant="secondary" className="demo-status-attention">Assisted</Badge><Badge variant="outline">Draft</Badge><Badge variant="secondary" className="demo-status-error">Provider error</Badge></div><p>Unknown is neutral. Saved input and reviewed content are separate.</p></section>
    <section><p className="demo-eyebrow">03 / Writing</p><h2>Space to think.</h2><label htmlFor="gallery-title" className="demo-input-label">Example title</label><Input id="gallery-title" placeholder="A decision worth revisiting" /><label htmlFor="gallery-note" className="demo-input-label">Notes</label><Textarea id="gallery-note" placeholder="Explain the trade-off in your own words…" rows={4} /></section>
    <section><p className="demo-eyebrow">04 / Interaction</p><h2>Guidance on demand.</h2><GuidanceDialog onHint={() => setSelected(true)} /><Accordion><AccordionItem value="detail"><AccordionTrigger>What makes a useful explanation?</AccordionTrigger><AccordionContent>Connect the constraints, the decision, and its consequences. State what you have not verified yet.</AccordionContent></AccordionItem></Accordion><label className="demo-gallery-switch"><Switch checked={selected} onCheckedChange={setSelected} /> Include contextual guidance</label></section>
    <section><p className="demo-eyebrow">05 / Activity progress</p><h2>A position, not a competence score.</h2><div className="demo-progress-label"><span>Question 1 of 3</span><span>Practice session</span></div><Progress value={1} max={3} aria-label="Practice session progress" /><p>Progress describes this activity only.</p></section>
    <section><p className="demo-eyebrow">06 / Recovery</p><h2>Keep the work. Explain the next step.</h2><Alert><Lightbulb size={16} /><AlertTitle>Feedback is taking longer</AlertTitle><AlertDescription>Example error message. Retry the request.</AlertDescription></Alert></section></div>
    <section className="demo-token-swatches" aria-label="Sensei color roles">{[['Canvas', palette.background], ['Reading', palette.card], ['Anchor', palette.sidebar], ['Action', palette.primary], ['Guidance', palette.guidance]].map(([name, color]) => <div key={name}><span style={{ background: color }} /><strong>{name}</strong><code>{color}</code></div>)}</section>
  </div>
}

export function Demo() {
  const [storedThemeId, setThemeId] = useState<ThemeId>(loadTheme)
  const themeId = resolveTheme(storedThemeId)
  const changeTheme = (id: ThemeId) => {
    applyTheme(id)
    persistTheme(id)
    setThemeId(id)
  }
  return <div className="demo-shell">
    <a className="demo-skip" href="#demo-main">Skip to content</a>
    <aside className="demo-sidebar">
      <a className="demo-brand" href="/ui-demo.html"><span className="demo-brand-mark">S<span>++</span></span><span>Sensei<span>++</span><small>Room to grow.</small></span></a>
      <p className="demo-nav-caption">Your workspace</p>
      <div className="demo-sidebar-bottom"><div className="demo-campus-mark" aria-hidden="true"><span /><span /><span /></div><h3>Good work starts<br />with a good question.</h3><p>A little curiosity goes a long way.</p><a href="/"><ArrowLeft size={15} /> Open the application</a></div>
      <div className="demo-sidebar-foot"><span className="demo-live-dot" /> UI demo <span>Local fixtures</span></div>
    </aside>
    <div className="demo-main">
      <header className="demo-topbar"><span>Workspace <ChevronRight size={13} /> <strong>Design preview</strong></span><div><ThemePicker themeId={themeId} onChange={changeTheme} /><Badge variant="secondary" className="demo-fixture-badge"><FlaskConical size={13} /> Interactive demo</Badge><span className="demo-avatar" aria-label="Sample user">JD</span></div></header>
      <main id="demo-main" tabIndex={-1}><Gallery themeId={themeId} /><footer className="demo-footer"><span>Sensei++ · Living Campus</span><span>Sample data · Stored on this device · No AI calls</span></footer></main>
    </div>
  </div>
}
