import { cn } from 'cn'
import { useEffect, useState, type ComponentProps } from 'react'
import { ArrowDown, ArrowRight, ArrowUpRight, BookOpen, Braces, FileText, GitBranch, ListChecks, ScanLine, Terminal, Layers3 } from 'lucide-react'
import { Accordion, AccordionContent, AccordionItem, AccordionTrigger } from './components/ui/accordion'
import { Card, CardContent, CardHeader } from './components/ui/card'
import { Tabs, TabsList, TabsTrigger, TabsContent } from './components/ui/tabs'
import { Badge } from './components/ui/badge'
import { Button, buttonVariants } from './components/ui/button'
import { copy, type Copy, type Language } from './copy'

const icon = import.meta.env.BASE_URL + 'sensei-icon.svg'
const setupUrl = import.meta.env.VITE_SENSEI_APP_URL as string | undefined
function appUrl(path: string) {
  if (setupUrl) return new URL(path.slice(1), setupUrl.replace(/\/?$/, '/')).href
  if (import.meta.env.DEV || ['localhost', '127.0.0.1'].includes(location.hostname)) return 'https://localhost:5173' + path
  return path
}
const workUrl = appUrl('/work')
const personalUrl = appUrl('/learn')
const stageIds = ['review', 'questions', 'report'] as const

function initialLanguage(): Language {
  const lang = new URLSearchParams(location.search).get('lang')
  if (lang === 'ru' || lang === 'en') return lang
  try {
    const saved = localStorage.getItem('sensei-public-language')
    if (saved === 'en' || saved === 'ru') return saved
  } catch { /* Storage is optional. */ }
  return navigator.language.startsWith('ru') ? 'ru' : 'en'
}

function LinkButton({ variant, ...props }: ComponentProps<'a'> & { variant?: 'outline' }) {
  return <a data-slot="button" className={cn(buttonVariants({ variant }))} data-variant={variant ?? "default"} {...props} />
}

function Brand({ label }: { label: string }) {
  return <a className="brand" href="#top"><img alt="" src={icon} width="33" height="33" /><span>{label}</span></a>
}

function Demo({ t }: { t: Copy }) {
  return <Card className="demo-window">
    <CardHeader className="window-bar">
      <div className="window-name"><Terminal size={15} aria-hidden /><span>{t.repo}</span></div>
      <Badge variant="outline">{t.badge}</Badge>
    </CardHeader>
    <CardContent>
      <Tabs defaultValue="review">
        <TabsList className="example-tabs" aria-label={t.demoAria}>
          {stageIds.map((stage, i) => <TabsTrigger key={stage} value={stage}>
            <span className="tab-index" aria-hidden>0{i + 1}</span>{t.stages[i]}
          </TabsTrigger>)}
        </TabsList>
        <TabsContent value="review" className="example-panel">
          <div className="example-meta"><span><GitBranch size={14} aria-hidden />{t.issue}</span><span className="status"><i />{t.status}</span></div>
          <h2>{t.sampleIssue}</h2>
          <div className="diff-label"><Braces size={13} aria-hidden />{t.change}</div>
          <pre className="diff"><code><span className="diff-dim">{t.exampleComment}</span><span><b>+</b> if (entry is not null)</span><span><b>+</b>     return entry;</span></code></pre>
          <aside className="finding"><ScanLine size={18} aria-hidden /><div><strong>{t.finding}</strong><p>{t.findingDetail}</p></div></aside>
        </TabsContent>
        <TabsContent value="questions" className="example-panel">
          <div className="example-meta"><span><ListChecks size={14} aria-hidden />{t.stageCaptions[1]}</span><span>01 / 01</span></div>
          <h2>{t.question}</h2>
          <div className="example-answer"><p>{t.answer}</p></div>
        </TabsContent>
        <TabsContent value="report" className="example-panel">
          <div className="example-meta"><span><FileText size={14} aria-hidden />{t.stageCaptions[2]}</span></div>
          <h2>{t.report}</h2>
          <div className="example-answer"><p>{t.reportBody}</p></div>
        </TabsContent>
      </Tabs>
    </CardContent>
  </Card>
}

export function App() {
  const [language, setLanguage] = useState(initialLanguage)
  const t = copy[language]
  useEffect(() => {
    document.documentElement.lang = language
    document.title = 'Sensei++ | ' + t.title.replace('\n', ' ')
    try { localStorage.setItem('sensei-public-language', language) } catch { /* Storage is optional. */ }
  }, [language, t.title])
  const features = [[Terminal, t.local, t.localText], [GitBranch, t.gitlab, t.gitlabText], [FileText, t.reporting, t.reportingText]] as const

  return <>
    <a href="#content" className="skip">{t.skip}</a>
    <header className="site-header" id="top">
      <div className="wrap header-row">
        <Brand label={t.brand} />
        <nav aria-label={t.overview}>
          <a href="#product">{t.overview}</a><a href="#example">{t.workflow}</a><a href="#faq">{t.faq}</a>
        </nav>
        <div className="header-actions">
          <Button variant="ghost" size="sm" aria-label={t.lang + ': ' + (language === 'en' ? 'Русский' : 'English')} lang={language === 'en' ? 'ru' : 'en'} onClick={() => setLanguage(language === 'en' ? 'ru' : 'en')}>{language === 'en' ? 'RU' : 'EN'}</Button>
          <LinkButton variant="outline" href={workUrl}>{t.open}<ArrowUpRight aria-hidden data-icon="inline-end" /></LinkButton>
        </div>
      </div>
    </header>
    <main id="content" tabIndex={-1}>
      <section className="hero" aria-labelledby="hero-heading">
        <div className="wrap hero-grid">
          <div className="hero-copy">
            <span className="eyebrow"><i />{t.kicker}</span>
            <h1 id="hero-heading">{t.title}</h1>
            <p>{t.intro}</p>
            <div className="hero-actions">
              <LinkButton href={workUrl}>{t.work}<ArrowUpRight aria-hidden data-icon="inline-end" /></LinkButton>
              <LinkButton variant="outline" href="#example">{t.see}<ArrowDown aria-hidden data-icon="inline-end" /></LinkButton>
            </div>
          </div>
          <div className="sample-stage" id="example" role="region" tabIndex={-1} aria-label={t.sample}>
            <span className="sample-coordinate" aria-hidden>FIG. 01 <span>/////</span></span>
            <Demo t={t} />
            <span className="sample-caption"><span className="caption-line" />{t.sample}</span>
          </div>
        </div>
      </section>
      <section className="product-band light" id="product" aria-labelledby="product-title">
        <div className="wrap">
          <div className="section-heading"><div><span className="eyebrow">{t.workLabel}</span><h2 id="product-title">{t.workTitle}</h2></div><p>{t.workIntro}</p></div>
          <div className="feature-grid">
            {features.map(([Icon, title, body], i) => <Card className="feature-card" key={title}>
              <CardHeader><span className="feature-icon"><Icon size={21} aria-hidden /></span><span className="feature-index">0{i + 1}</span></CardHeader>
              <CardContent><h3>{title}</h3><p>{body}</p></CardContent>
            </Card>)}
          </div>
          <Card className="personal-card">
            <CardHeader><span className="eyebrow">{t.personalLabel}</span><h2>{t.personalTitle}</h2><p>{t.personalText}</p>
              <div><LinkButton variant="outline" href={personalUrl}>{t.personal}<ArrowRight aria-hidden data-icon="inline-end" /></LinkButton></div>
            </CardHeader>
            <CardContent className="topic-sample"><Layers3 aria-hidden size={23} /><div>{t.topics.map(topic => <Badge variant="outline" key={topic}>{topic}</Badge>)}</div><BookOpen aria-hidden size={21} /></CardContent>
          </Card>
        </div>
      </section>
      <section className="faq-band" id="faq" aria-labelledby="faq-title">
        <div className="wrap faq-grid">
          <div><span className="eyebrow">FAQ</span><h2 id="faq-title">{t.faqTitle}</h2></div>
          <Accordion>
            {t.questions.map(([question, answer], i) => <AccordionItem value={'faq-' + i} key={i}>
              <AccordionTrigger>{question}</AccordionTrigger>
              <AccordionContent><p>{answer}</p></AccordionContent>
            </AccordionItem>)}
          </Accordion>
        </div>
      </section>
      <section className="final-band">
        <div className="wrap final-row"><div><h2>{t.bottomTitle}</h2><p>{t.bottomText}</p></div><div className="hero-actions">
          <LinkButton href={workUrl}>{t.work}<ArrowUpRight aria-hidden data-icon="inline-end" /></LinkButton>
          <LinkButton variant="outline" href={personalUrl}>{t.personal}<ArrowRight aria-hidden data-icon="inline-end" /></LinkButton>
        </div></div>
      </section>
    </main>
    <footer className="wrap footer"><Brand label={t.brand} /><span>{t.footer}</span></footer>
  </>
}
