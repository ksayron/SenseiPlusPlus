import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import {
  Background,
  getViewportForBounds,
  ReactFlow,
  ReactFlowProvider,
  MarkerType,
  MiniMap,
  useReactFlow,
  useViewport,
  type Connection,
  type NodeChange,
  type XYPosition,
} from '@xyflow/react'
import {
  ArrowLeft,
  Boxes,
  ChevronDown,
  Download,
  FilePlus2,
  Grid3X3,
  LayoutTemplate,
  Maximize,
  Minus,
  Plus,
  Redo2,
  Trash2,
  Undo2,
  Upload,
  Waypoints,
  X,
} from 'lucide-react'
import { useAccount } from '../../auth/AccountContext'
import { useLocale } from '../../i18n'
import {
  blank,
  canConnect,
  catalog,
  createBlock,
  groups,
  maxBlocks,
  maxWires,
  nextId,
  packets,
  parseBoard,
  paste,
  roles,
  section,
  wireId,
  type BlockRole,
  type Board,
} from './sandboxModel'
import { sandboxLayout } from './sandboxEngine'
import { arrange, template, templates, type Template } from './sandboxTemplates'
import { Inspector, Library, Part, RouteEdge, type FlowWire, type PartNode } from './SandboxParts'
import { SandboxConsole, type Playback } from './SandboxConsole'
import '@xyflow/react/dist/style.css'
import './sandbox.css'

const nodeTypes = { part: Part }
const edgeTypes = { route: RouteEdge }
const paused: Playback = { index: 0, speed: 1, playing: false }
const fitOptions = { padding: { top: '68px', bottom: '86px', left: '28px', right: '28px' }, maxZoom: 1.15 } as const
const portrait = () => matchMedia('(max-width: 860px) and (orientation: portrait)').matches
const compact = () => matchMedia('(max-width: 860px)').matches
function load(key: string) {
  try {
    const json = localStorage.getItem(key)
    return { board: json ? parseBoard(json) : blank, failed: false }
  } catch {
    return { board: blank, failed: true }
  }
}
function download(board: Board) {
  const a = document.createElement('a')
  a.href = URL.createObjectURL(new Blob([JSON.stringify(board, null, 2)], { type: 'application/json' }))
  a.download = 'sensei-system.json'
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 1000)
}
function Zoom() {
  const { zoom } = useViewport()
  return <span>{Math.round(zoom * 100)}%</span>
}
export default function SandboxPage({ returnTo }: { returnTo: string }) {
  const owner = useAccount().id
  const [params] = useSearchParams()
  const key = params.get('example') ?? ''
  const example = Object.hasOwn(templates,key) ? key as Template : undefined
  const exit = new URLSearchParams(params)
  const exercise = exit.get('exercise')
  const back = exercise && /^[a-z0-9-]+$/.test(exercise) ? '/practice/scenarios/'+exercise : '/practice'
  exit.delete('example')
  exit.delete('exercise')
  const base = 'sensei:sandbox:v1:' + owner
  return (
    <ReactFlowProvider key={base+key}>
      <Editor returnTo={example ? back+(exit.size?'?'+exit:'') : returnTo} libraryKey={base+':designs'} example={example} storage={base+(example?':example:'+example:'')} />
    </ReactFlowProvider>
  )
}

function Editor({ returnTo, storage, libraryKey, example }: { returnTo: string; storage: string; libraryKey:string; example?:Template }) {
  const ru = useLocale() === 'ru'
  const copyText = (en: string, local: string) => (ru ? local : en)
  const flow = useReactFlow<PartNode, FlowWire>()
  const surface = useRef<HTMLDivElement>(null)
  const file = useRef<HTMLInputElement>(null)
  const [initial] = useState(() => {
    const saved = load(storage)
    if (!saved.failed && example && localStorage.getItem(storage) === null)
      return {board:portrait()?arrange(template(example),true):template(example),failed:false}
    return saved
  })
  const [name,setName] = useState('')
  const [designs,setDesigns] = useState<{name:string; board:Board}[] | null>(()=>{
    try {
      const items = JSON.parse(localStorage.getItem(libraryKey) ?? '[]')
      if (!Array.isArray(items)) return null
      return items.map(item=>({name:String(item.name),board:parseBoard(JSON.stringify(item.board))}))
    } catch { return null }
  })
  function saveDesign(label:string, design:Board) {
    if (!label.trim() || !designs) return
    const exists = designs.some(d=>d.name===label.trim())
    if (exists && !window.confirm(copyText('Replace the saved design? The earlier copy will be lost.','Заменить сохранённую схему? Предыдущая копия будет потеряна.'))) return
    try {
      const next = [{name:label.trim(),board:design},...designs.filter(d=>d.name!==label.trim())]
      localStorage.setItem(libraryKey,JSON.stringify(next))
      setDesigns(next)
      setName('')
    } catch { notify(copyText('Could not save this design on the device. Export the board as JSON.','Не удалось сохранить схему на устройстве. Экспортируйте её в JSON.')) }
  }
  const [board, render] = useState(initial.board)
  const [saved, mark] = useState(!initial.failed)
  const [past, history] = useState<Board[]>([])
  const [future, redoStack] = useState<Board[]>([])
  const [selection, select] = useState<string[]>([])
  const [line, selectLine] = useState('')
  const [library, open] = useState(() => !compact())
  const [pending, linkFrom] = useState<{ from: string; port: string; point: XYPosition }>()
  const [menu, showMenu] = useState(false)
  const [snap, grid] = useState(true)
  const [message, notify] = useState('')
  const [player, setPlayer] = useState(paused)
  const [session, start] = useState(0)
  const buffer = useRef<Board>(blank)
  const drag = useRef<Board | null>(null)
  const append = useRef(false)
  const { blocks, edges } = board
  const block = selection.length === 1 ? blocks.find((b) => b.id === selection[0]) : undefined
  const wire = edges.find((e) => wireId(e) === line)
  const { result, index } = player
  const active = !result?.limited ? result?.events[index] : undefined
  const manual = useRef(false)
  const fit = () => {
    manual.current = false
    const pane = surface.current
    const current = flow.getNodes()
    if (!pane || !current.length) return
    // Read the visible canvas directly. The flow store can still have the previous
    // height in the frame that opens the trace or the component inspector.
    const viewport = getViewportForBounds(
      flow.getNodesBounds(current),
      pane.clientWidth,
      pane.clientHeight,
      0.08,
      fitOptions.maxZoom,
      fitOptions.padding,
    )
    void flow.setViewport(viewport)
  }
  const resize = useEffectEvent(() => {
    if (!manual.current && blocks.length && !drag.current) fit()
  })
  useEffect(() => {
    let pending = 0
    const observer = new ResizeObserver(() => {
      cancelAnimationFrame(pending)
      pending = requestAnimationFrame(() => resize())
    })
    observer.observe(surface.current!)
    return () => {
      cancelAnimationFrame(pending)
      observer.disconnect()
    }
  }, [])
  function locate(id: string) {
    const b = blocks.find((b) => b.id === id)
    if (!b) return
    manual.current = true
    void flow.setCenter(b.x + 88, b.y + 43, { zoom: 1.1 })
  }
  const frame = () => requestAnimationFrame(() => requestAnimationFrame(fit))
  function focus(ids: string[] = [], edge = '') {
    select(ids)
    selectLine(edge)
    showMenu(false)
    linkFrom(undefined)
    if (compact()) open(false)
  }
  function apply(next: Board, layout = false) {
    render(next)
    if (!layout) setPlayer({ ...paused, speed: player.speed })
    try {
      localStorage.setItem(storage, JSON.stringify(next))
      mark(true)
    } catch {
      mark(false)
    }
  }
  function commit(next: Board, layout = false, before = board) {
    if (next.blocks.some((b) => Math.abs(b.x) > 1000000 || Math.abs(b.y) > 1000000) || nextId(next) > 99999000) {
      notify(
        copyText(
          'Cannot place components at this position. Move closer to the center.',
          'Не удалось разместить компоненты. Переместитесь ближе к центру.',
        ),
      )
      return false
    }
    if (next.blocks.length > maxBlocks || next.edges.length > maxWires) {
      notify(
        copyText(
          'Board limit reached (250 components, 1,500 connections).',
          'Достигнут предел схемы (250 компонентов, 1500 соединений).',
        ),
      )
      return false
    }
    history([...past.slice(-59), before])
    redoStack([])
    apply(next, layout)
    notify('')
    return true
  }
  function undo(redo = false) {
    const stack = redo ? future : past
    const next = stack.at(-1)
    if (!next) return
    if (redo) {
      redoStack(stack.slice(0, -1))
      history([...past, board])
    } else {
      history(stack.slice(0, -1))
      redoStack([...future, board])
    }
    focus()
    apply(next)
    if (!blocks.length || Math.abs(blocks.length - next.blocks.length) > 1) frame()
  }
  function replace(next: Board) {
    commit(next)
    focus()
    start(session + 1)
    if (next.blocks.length) frame()
    else void flow.setViewport({ x: 0, y: 0, zoom: 1 })
  }
  function add(role: BlockRole, point?: XYPosition) {
    const rect = surface.current!.getBoundingClientRect()
    const center =
      (!point && pending?.point) ||
      flow.screenToFlowPosition(point ?? { x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 })
    const n = nextId(board)
    const b = createBlock(role, n, Math.round((center.x - 90) / 10) * 10, Math.round((center.y - 44) / 10) * 10)
    if (!point) {
      const x = b.x,
        y = b.y
      let i = 0
      while (blocks.some((a) => Math.abs(a.x - b.x) < 196 && Math.abs(a.y - b.y) < 110)) {
        i++
        b.x = x + [0, 230, -230][i % 3]
        b.y = y + Math.ceil(Math.floor(i / 3) / 2) * 140 * (Math.floor(i / 3) % 2 ? 1 : -1)
      }
    }
    const next = { ...board, blocks: [...blocks, b] }
    if (pending) {
      const edge = { from: pending.from, port: pending.port, to: b.id }
      if (canConnect(next, edge)) next.edges = [...edges, edge]
    }
    if (!commit(next)) return
    focus(role === 'note' || role === 'custom' ? [b.id] : [])
    if (!point) {
      const pos = flow.flowToScreenPosition(b)
      if (
        pos.x < rect.left + 10 ||
        pos.x + 200 * flow.getZoom() > rect.right ||
        pos.y < rect.top + 30 ||
        pos.y + 110 * flow.getZoom() > rect.bottom
      )
        frame()
    }
  }
  function remove() {
    if (!selection.length && !wire) return
    commit({
      ...board,
      blocks: blocks.filter((b) => !selection.includes(b.id)),
      edges: edges.filter((e) => e !== wire && !selection.includes(e.from) && !selection.includes(e.to)),
    })
    focus()
  }
  function insert(copy: Board) {
    if (!copy.blocks.length) return
    let dy = 130
    while (copy.blocks.some((c) => blocks.some((b) => Math.abs(c.x + 40 - b.x) < 175 && Math.abs(c.y + dy - b.y) < 95)))
      dy += 130
    const next = paste(board, copy, 40, dy)
    if (commit(next)) {
      focus(next.blocks.slice(blocks.length).map((b) => b.id))
      frame()
    }
  }
  async function importFile(upload: File) {
    try {
      if (upload.size > 4000000) throw Error('size')
      const next = parseBoard(await upload.text())
      if (append.current) insert(next)
      else replace(next)
    } catch {
      notify(
        copyText(
          'Cannot open this file. Choose a valid sandbox JSON export.',
          'Не удалось открыть файл. Выберите JSON-файл, экспортированный из песочницы.',
        ),
      )
    }
  }
  function connect(c: Connection, old?: string) {
    const edge = { from: c.source, to: c.target, port: c.sourceHandle ?? '' }
    const rest = edges.filter((e) => wireId(e) !== old)
    if (canConnect({ ...board, edges: rest }, edge)) {
      commit({
        ...board,
        edges: old ? edges.map((e) => (wireId(e) === old ? { ...e, ...edge } : e)) : [...edges, edge],
      })
      focus()
    }
  }
  function nodeChanges(changes: NodeChange<PartNode>[]) {
    const selected = new Set(selection)
    const positions = new Map<string, XYPosition>()
    let changed = false,
      dragging = false
    for (const c of changes) {
      if (c.type === 'select') {
        changed = true
        if (c.selected) selected.add(c.id)
        else selected.delete(c.id)
      }
      if (c.type === 'position' && c.position) {
        positions.set(c.id, c.position)
        dragging ||= !!c.dragging
      }
    }
    if (changed) {
      select([...selected])
      if (selected.size) selectLine('')
    }
    if (!positions.size) return
    const next = { ...board, blocks: blocks.map((b) => (positions.has(b.id) ? { ...b, ...positions.get(b.id) } : b)) }
    if (dragging) {
      drag.current ??= board
      render(next)
    } else {
      commit(next, true, drag.current ?? board)
      drag.current = null
    }
  }
  const shortcuts = useEffectEvent((event: KeyboardEvent) => {
    if (event.key === 'Escape') {
      focus()
      return
    }
    if (event.target instanceof HTMLElement && event.target.closest('input,textarea,select,[contenteditable=true]'))
      return
    const mod = event.ctrlKey || event.metaKey
    const key = event.key.toLowerCase()
    if (mod && key === 'z') undo(event.shiftKey)
    else if (mod && key === 'y') undo(true)
    else if (mod && key === 'a') focus(blocks.map((b) => b.id))
    else if (mod && key === 'c' && selection.length) buffer.current = section(board, selection)
    else if (mod && key === 'v' && buffer.current.blocks.length) insert(buffer.current)
    else if (mod && key === 'd' && selection.length) insert(section(board, selection))
    else if (mod && key === 'enter')
      surface.current?.closest('.sensei-sandbox')?.querySelector<HTMLFormElement>('form')?.requestSubmit()
    else if (!mod && (key === 'delete' || key === 'backspace')) remove()
    else if (!mod && key === '1') fit()
    else if (!mod && (key === '+' || key === '=')) {
      manual.current = true
      void flow.zoomIn()
    } else if (!mod && key === '-') {
      manual.current = true
      void flow.zoomOut()
    } else return
    event.preventDefault()
  })
  useEffect(() => {
    const keydown = (e: KeyboardEvent) => shortcuts(e)
    window.addEventListener('keydown', keydown)
    return () => window.removeEventListener('keydown', keydown)
  }, [])
  const names = new Map(sandboxLayout(blocks, ru).mission.nodes.map((b) => [b.id, b.title]))
  const nodes: PartNode[] = blocks.map((b) => ({
    id: b.id,
    className: active?.bad && active.from===b.id ? 'sd-failed-node' : undefined,
    position: { x: b.x, y: b.y },
    type: 'part',
    width: 176,
    height: b.role === 'note' ? 132 : 86,
    selected: selection.includes(b.id),
    ariaRole: 'button',
    ariaLabel: copyText('Move: ', 'Переместить: ') + names.get(b.id),
    data: {
      block: b,
      vertical: board.vertical,
      ru,
      stats: result && !result.limited ? result.stats.get(b.id) : undefined,
      active: active?.from === b.id ? active.id : undefined,
    },
  }))
  const routes: FlowWire[] = edges.map((e) => {
    const id = wireId(e),
      live = active?.wire === id,
      selected = line === id
    const count = !result?.limited ? result?.links.get(id) : undefined
    const color =
      e.down || result?.broken.has(id) || (live && (active.bad || active.kind === 'retry'))
        ? '#ff8993'
        : live || selected
          ? '#61ceff'
          : count
            ? '#80b7ce'
            : '#788798'
    return {
      id,
      type: 'route',
      source: e.from,
      sourceHandle: e.port,
      target: e.to,
      targetHandle: 'in',
      selected,
      ariaLabel: names.get(e.from) + ' → ' + names.get(e.to),
      markerEnd: { type: MarkerType.ArrowClosed, color, width: 17, height: 17 },
      style: { stroke: color, strokeWidth: live || selected ? 3 : 2, strokeDasharray: e.down ? '5 5' : undefined },
      label: [e.label, e.filter && packets[e.filter][+ru], count].filter(Boolean).join(' · '),
      data: { active: live ? active.operationType : undefined, playing: player.playing, speed: player.speed },
    }
  })
  const useTemplate = (key: Template) => replace(portrait() ? arrange(template(key), true) : template(key))
  const picker = (merge: boolean) => {
    append.current = merge
    showMenu(false)
    file.current?.click()
  }
  return (
    <main className="sensei-sandbox">
      <header className="sd-header">
        <Link
          to={returnTo}
          aria-label={copyText('Back to Practice', 'Назад к практике')}
          title={copyText('Back to Practice', 'Назад к практике')}
        >
          <ArrowLeft />
        </Link>
        <h1>{copyText('Sandbox', 'Песочница')}</h1>
        <span className="sd-status">
          {copyText('Ungraded', 'Без оценки')} ·{' '}
          {saved ? copyText('Saved on this device', 'Сохранено на устройстве') : copyText('Not saved', 'Не сохранено')}
        </span>
        <div className="sd-actions">
          <button title={copyText('Undo', 'Отменить')} disabled={!past.length} onClick={() => undo()}>
            <Undo2 />
          </button>
          <button title={copyText('Redo', 'Повторить')} disabled={!future.length} onClick={() => undo(true)}>
            <Redo2 />
          </button>
          <button
            title={copyText('Clear board', 'Очистить доску')}
            disabled={!blocks.length}
            onClick={() => replace(blank)}
          >
            <Trash2 />
          </button>
          <button aria-expanded={menu} onClick={() => showMenu(!menu)}>
            <LayoutTemplate />
            {copyText('Designs', 'Схемы')}
            <ChevronDown />
          </button>
        </div>
        <input
          hidden
          ref={file}
          type="file"
          accept=".json,application/json"
          onChange={(e) => {
            const f = e.target.files?.[0]
            if (f) void importFile(f)
            e.target.value = ''
          }}
        />
        {menu && (
          <div className="sd-menu">
            <h3>{copyText('Saved on this device','Сохранено на устройстве')}</h3>
            {designs ? <>
              <form onSubmit={e=>{e.preventDefault();saveDesign(name,board)}}>
                <input aria-label={copyText('Design name','Название схемы')} placeholder={copyText('Design name','Название схемы')} maxLength={70} value={name} onChange={e=>setName(e.target.value)}/>
                <button disabled={!name.trim() || !blocks.length}>{copyText('Save a copy','Сохранить копию')}</button>
              </form>
              {designs.map(d=><div className="sd-design" key={d.name}>
                <button onClick={()=>replace(d.board)}>{d.name}</button>
                <button onClick={()=>{
                  const prefix = d.name.slice(0,55)
                  let n=2
                  while(designs.some(x=>x.name===prefix+' ('+n+')')) n++
                  saveDesign(prefix+' ('+n+')',d.board)
                }}>{copyText('Duplicate','Дублировать')}</button>
              </div>)}
            </> : <p role="alert">{copyText('Cannot read saved designs.','Не удалось прочитать сохранённые схемы.')}</p>}
            <details><summary>{copyText('Connections and shortcuts','Связи и сочетания клавиш')}</summary>
              <p>{copyText('Drag from an output to an input. Shift + drag selects components.','Перетащите выход на вход. Для выделения удерживайте Shift.')}</p>
              <p>Ctrl+D · {copyText('Duplicate selection','Дублировать выделение')}<br/>Ctrl+Enter · {copyText('Run','Запустить')}<br/>Ctrl+Z · {copyText('Undo','Отменить')}</p>
            </details>
            <hr/>
            <h3>{copyText('Replace board with example', 'Заменить схему примером')}</h3>
            {Object.entries(templates).map(([id, text]) => (
              <button key={id} onClick={() => useTemplate(id as Template)}>
                {text[+ru]}
              </button>
            ))}
            <hr />
            <button onClick={() => picker(false)}>
              <Upload />
              {copyText('Open JSON', 'Открыть JSON')}
            </button>
            <button onClick={() => picker(true)}>
              <FilePlus2 />
              {copyText('Insert from JSON', 'Вставить из JSON')}
            </button>
            <button
              onClick={() => {
                download(board)
                showMenu(false)
              }}
            >
              <Download />
              {copyText('Export board', 'Экспортировать схему')}
            </button>
          </div>
        )}
      </header>
      {(!saved || message) && (
        <div className="sd-warning" role="alert">
          {message ||
            copyText(
              'Local save unavailable. Export the board before leaving.',
              'Не удалось сохранить схему на устройстве. Экспортируйте её перед выходом.',
            )}
          {message && (
            <button onClick={() => notify('')}>
              <X />
            </button>
          )}
        </div>
      )}
      <div className="sd-workspace" onPointerDown={() => showMenu(false)}>
        {library && (
          <Library
            key={pending?.from}
            ru={ru}
            add={add}
            origin={pending && names.get(pending.from)}
            close={() => {
              open(false)
              linkFrom(undefined)
            }}
          />
        )}
        <div
          className="board"
          ref={surface}
          onDragOver={(e) => {
            e.preventDefault()
            e.dataTransfer.dropEffect = 'copy'
          }}
          onDrop={(e) => {
            e.preventDefault()
            const kind = e.dataTransfer.getData('application/sensei-component') as BlockRole
            if (roles.includes(kind)) add(kind, { x: e.clientX, y: e.clientY })
          }}
        >
          <ReactFlow<PartNode, FlowWire>
            key={board.vertical ? 'vertical' : 'horizontal'}
            nodeExtent={[
              [-999900, -999900],
              [999900, 999900],
            ]}
            nodes={nodes}
            edges={routes}
            nodeTypes={nodeTypes}
            edgeTypes={edgeTypes}
            colorMode="dark"
            minZoom={0.08}
            maxZoom={2.5}
            fitView
            fitViewOptions={fitOptions}
            snapToGrid={snap}
            snapGrid={[10, 10]}
            deleteKeyCode={null}
            multiSelectionKeyCode={['Meta', 'Control', 'Shift']}
            onNodesChange={nodeChanges}
            onPaneClick={() => focus()}
            onConnect={connect}
            onMoveStart={(e) => {
              if (e) manual.current = true
            }}
            onConnectEnd={(e, c) => {
              if (!c.fromNode || c.fromHandle?.type !== 'source' || c.toNode || c.isValid !== null || !c.fromHandle.id)
                return
              const pointer = 'changedTouches' in e ? e.changedTouches[0] : e
              const point = flow.screenToFlowPosition({ x: pointer.clientX, y: pointer.clientY })
              focus()
              open(true)
              linkFrom({ from: c.fromNode.id, port: c.fromHandle.id, point })
            }}
            onReconnect={(old, c) => connect(c, old.id)}
            onEdgeClick={(_, e) => focus([], e.id)}
            onEdgesChange={(changes) => {
              if (
                changes.length === 1 &&
                changes[0].type === 'select' &&
                changes[0].selected &&
                !flow.getNodes().some((n) => n.selected)
              )
                focus([], changes[0].id)
            }}
            aria-label={copyText('System diagram', 'Схема системы')}
            ariaLabelConfig={
              ru
                ? {
                    'node.a11yDescription.default': 'Enter для выбора, стрелки для перемещения, Delete для удаления.',
                    'edge.a11yDescription.default': 'Enter для выбора, Delete для удаления.',
                    'handle.ariaLabel': 'Точка соединения',
                    'node.a11yDescription.ariaLiveMessage': ({ x, y }) => 'Положение ' + x + ', ' + y,
                    'minimap.ariaLabel': 'Мини-карта',
                  }
                : {}
            }
          >
            <Background gap={20} size={1.3} color="#354051" />
            {blocks.length > 8 && (
              <MiniMap
                pannable
                zoomable
                nodeColor={(n) => groups[catalog[(n as PartNode).data.block.role].group][2]}
                maskColor="#0d131bbb"
              />
            )}
          </ReactFlow>
          <div className="sd-tools">
            {!library && (
              <button
                aria-label={copyText('Components', 'Компоненты')}
                onClick={() => {
                  focus()
                  open(true)
                }}
              >
                <Boxes />
                {copyText('Components', 'Компоненты')}
              </button>
            )}
            <button
              title={copyText('Snap to grid', 'Привязка к сетке')}
              aria-pressed={snap}
              onClick={() => grid(!snap)}
            >
              <Grid3X3 />
            </button>
            <button
              title={copyText('Arrange components', 'Упорядочить компоненты')}
              disabled={!blocks.length}
              onClick={() => {
                commit(arrange(board, portrait()), true)
                frame()
              }}
            >
              <Waypoints />
            </button>
            {!!blocks.length && (
              <select
                className="sd-jump"
                aria-label={copyText('Find on canvas', 'Найти на схеме')}
                value=""
                onChange={(e) => locate(e.target.value)}
              >
                <option value="" disabled>
                  {copyText('Find on canvas', 'Найти на схеме')}
                </option>
                {blocks.map((b) => (
                  <option key={b.id} value={b.id}>
                    {names.get(b.id)}
                  </option>
                ))}
              </select>
            )}
          </div>
          {!blocks.length && (
            <div className="sd-empty">
              <h2>{copyText('Start a system design', 'Создание схемы')}</h2>
              <p>
                {copyText(
                  'Drag a component onto the canvas or open an example.',
                  'Перетащите компонент на схему или откройте пример.',
                )}
              </p>
              <button
                className="sd-primary"
                onClick={() => {
                  if (!library) open(true)
                  else surface.current?.parentElement?.querySelector<HTMLInputElement>('input')?.focus()
                }}
              >
                <Plus />
                {copyText('Add component', 'Добавить компонент')}
              </button>
              <div>
                {(['web', 'jobs', 'orders'] as const).map((key) => (
                  <button key={key} onClick={() => useTemplate(key)}>
                    {templates[key][+ru]}
                  </button>
                ))}
              </div>
            </div>
          )}
          <div className="sd-zoom">
            <button
              title={copyText('Zoom out', 'Уменьшить')}
              onClick={() => {
                manual.current = true
                void flow.zoomOut()
              }}
            >
              <Minus />
            </button>
            <Zoom />
            <button
              title={copyText('Zoom in', 'Увеличить')}
              onClick={() => {
                manual.current = true
                void flow.zoomIn()
              }}
            >
              <Plus />
            </button>
            <button title={copyText('Fit to view', 'Показать всю схему')} onClick={fit}>
              <Maximize />
            </button>
          </div>
          {!!blocks.length && (
            <div className="sd-help">
              {copyText(
                'Drag between ports to connect · Shift + drag to select',
                'Соедините порты мышью · Shift и перетаскивание для выделения',
              )}
            </div>
          )}
        </div>
        {(!!selection.length || wire) && (
          <Inspector
            key={line || selection.join()}
            board={board}
            ru={ru}
            block={block}
            edge={wire}
            count={selection.length}
            change={commit}
            close={() => focus()}
            remove={remove}
            stats={block && !result?.limited ? result?.stats.get(block.id) : undefined}
            duplicate={() => insert(section(board, selection))}
            savePart={() => download(section(board, selection))}
            selectWire={(id) => focus([], id)}
          />
        )}
      </div>
      <SandboxConsole key={session} board={board} ru={ru} player={player} set={setPlayer} locate={locate} />
    </main>
  )
}
