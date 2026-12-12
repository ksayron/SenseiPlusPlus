import { useAccount } from '../auth/AccountContext'
import { t, useLocale, plural } from '../i18n'
import { Button } from "../components/ui/button";
import { ui } from "./uiMessages";
import { lazy, useEffect, useRef, useState, type ReactNode } from "react";
import {
  Link,
  NavLink,
  Navigate,
  Route,
  Routes,
  useMatch,
  useNavigate,
  useParams,
  useSearchParams,
} from "react-router-dom";
import { getOwnerId } from "../api";
import { all, read, send } from "./api";
import type {
  Material,
  Mutation,
  Preview,
  RoadmapView,
  Session,
  Setup,
} from "./contracts";
import { exerciseTypes } from "./contracts";
import { MaterialBlocks } from "./Content";
import { messages } from "./messages";
import "./learning.css";
import { useLoad } from "./useLoad";
import { OfflineStatus } from '../offline/OfflinePage';
import { MaterialLibrary, ReadingHome, BookmarksPage } from './MaterialLibrary';
import { PendingLessonAward, type LessonAward } from './lessonScore'
import { CoursePage } from './CoursePage';
import { materialLibraryUrl } from './materialHierarchy';

// Do not evaluate the lesson exercise bank when browsing the catalogue.
const MaterialPage = lazy(() => import('./MaterialPage').then(m => ({ default: m.MaterialPage })))

export function ErrorNotice({ error }: { error?: string }) {
  useLocale();
  return error ? (
    <p role="alert" className="learning-error">
      {t(error)}
    </p>
  ) : null;
}
export function LearningPage() {
  const locale = useLocale()
  const award = useRef<LessonAward | null>(null)
  const course = useMatch('/learn/courses/:subject')?.params.subject
  const isWork = useAccount().accountType === 'Work';
  const reader = useMatch('/learn/materials/:id')
  const [owner, setOwner] = useState(getOwnerId);
  useEffect(() => {
    if (!course || award.current?.course !== course || award.current?.owner !== owner) award.current = null
  }, [reader?.params.id, course, owner, locale])
  useEffect(() => {
    const update = () => setOwner(getOwnerId());
    window.addEventListener("sensei-owner-change", update);
    window.addEventListener("storage", update);
    return () => {
      window.removeEventListener("sensei-owner-change", update);
      window.removeEventListener("storage", update);
    };
  }, []);
  return (
    <div className="learning" key={owner}>
      {!reader && <nav className="learning-nav" aria-label={ui.learning}>
        <NavLink to="/learn" end>{ui.learningHome}</NavLink>
        <NavLink to="/learn/materials">{t("Material library")}</NavLink>
        <NavLink to="/learn/bookmarks">{t("Bookmarks")}</NavLink>
      </nav>}
      {!isWork && <OfflineStatus />}
      <PendingLessonAward.Provider value={award}>
      <Routes>
        <Route path="/learn" element={<ReadingHome />} />
        <Route path="/learn/courses/:subject" element={<CoursePage />} />
        <Route path="/learn/materials" element={<MaterialLibrary />} />
        <Route path="/learn/materials/:id" element={<MaterialPage />} />
        <Route path="/learn/bookmarks" element={<BookmarksPage />} />
        <Route path="/learn/topics" element={<Navigate to="/learn/materials" replace />} />
        <Route path="/learn/topics/:id" element={<MaterialSectionRedirect />} />
        {!isWork && <Route path="/learn/roadmaps/:id" element={<RoadmapWorkspace />} />}
        <Route
          path="*"
          element={
            <p>
              {ui.learningPageNotFound}
              <Link to="/learn">{ui.returnHome}</Link>
            </p>
          }
        />
      </Routes>
      </PendingLessonAward.Provider>
    </div>
  );
}
function MaterialSectionRedirect() {
  const { id } = useParams();
  const [query] = useSearchParams();
  return <Navigate to={materialLibraryUrl(query, id ?? null)} replace />;
}
export function MaterialReader({ id, heading, material }: { id: string; heading?: string; material?: Material }) {
  useLocale();
  const state = useLoad(() => material ? Promise.resolve(material) : read<Material>(`learning/materials/${id}`), id);
  const operation = useRef({ id, operationId: crypto.randomUUID() });
  const [activityError, setActivityError] = useState("");
  async function recordView() {
    if (operation.current.id !== id)
      operation.current = { id, operationId: crypto.randomUUID() };
    try {
      await send("learning/material-views", {
        operationId: operation.current.operationId,
        materialVersionId: id,
      });
      setActivityError("");
    } catch (error) {
      setActivityError((error as Error).message);
    }
  }
  useEffect(() => {
    if (state.data) void recordView();
  }, [state.data]);
  return (
    <>
      <ErrorNotice error={state.error} />
      {state.data && (
        <>
          <small>
            {ui.contentLanguage}
            {t(state.data.locale === 'en' ? 'English' : state.data.locale === 'ru' ? 'Russian' : state.data.locale)}
          </small>
          <MaterialBlocks headingLevel={heading ? 2 : 3} blocks={heading && state.data.blocks[0]?.kind === "heading" && state.data.blocks[0].text === heading ? state.data.blocks.slice(1) : state.data.blocks} />
          {activityError && (
            <div role="status">
              <p>
                {ui.readingActivityWasNotAcknowledged}
                {t(activityError)}
              </p>
              <Button variant="secondary" onClick={() => void recordView()}>
                {ui.retryRecordingThisView}
              </Button>
            </div>
          )}
        </>
      )}
    </>
  );
}
export function SessionSetup() {
  const locale = useLocale();
  const [query] = useSearchParams();
  const navigate = useNavigate();
  const [count, setCount] = useState(() => query.get("count") === "3" ? 3 : 5);
  const practicalFormats = exerciseTypes.filter(type => !['Flashcard', 'MultipleChoice'].includes(type));
  const [types, setTypes] = useState<typeof exerciseTypes>(() => {
    const requested = query.getAll('type').filter(type => practicalFormats.includes(type as typeof exerciseTypes[number]));
    return requested.length ? requested as typeof exerciseTypes : practicalFormats;
  });
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [operation, setOperation] = useState<string | null>(null);
  const setup: Setup = {
    count,
    types: types.length ? types : practicalFormats,
    conceptId: query.get("conceptId") ?? undefined,
    roadmapStageId: query.get("roadmapStageId") ?? undefined,
    enrollmentId: query.get("enrollmentId") ?? undefined,
    locale,
    feedbackPolicy: "Immediate",
    returnContext: query.get("returnContext") ?? "/practice",
  };
  const key = JSON.stringify(setup);
  const preview = useLoad(
    () => send<Preview>("learning/session-previews", setup),
    key,
  );
  const existing = useLoad(
    () => all<Session>("learning/sessions?resumable=true"),
    "existing",
  );
  async function start() {
    setBusy(true);
    setError("");
    const op = operation ?? crypto.randomUUID();
    setOperation(op);
    try {
      const result = await send<Mutation>("learning/sessions", {
        operationId: op,
        setup,
      });
      navigate(`/practice/sessions/${result.session.id}`);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <section className="learning-panel">
      <h2>{ui.makeRoomForPractice}</h2>
      <p>{ui.fixedCountNoTimerYouDecideWhenToContinue}</p>
      <ErrorNotice error={error || preview.error} />
      {existing.data?.map((s) => (
        <div className="learning-error" key={s.id}>
          <p>
            {ui.a}
            {t(s.state)}
            {ui.sessionIsWaiting}
          </p>
          <Link to={`/practice/sessions/${s.id}`}>{ui.resumeExisting}</Link>
          <Button variant="secondary"
            onClick={() =>
              void send(
                `learning/sessions/${s.id}/end`,
                { operationId: crypto.randomUUID() },
                s.versionToken,
              )
                .then(() => {
                  existing.reload();
                  navigate(`/practice/sessions/${s.id}/summary`);
                })
                .catch((e) => setError(e.message))
            }
          >
            {ui.endExistingAndViewPartialSummary}
          </Button>
        </div>
      ))}
      <fieldset disabled={busy || operation !== null}>
        <legend>{ui.sessionSize}</legend>
        {[3, 5, 10].map((n) => (
          <label className="inline-choice" key={n}>
            <input
              type="radio"
              checked={count === n}
              onChange={() => setCount(n)}
            />
            {plural(n, "упражнение", "упражнения", "упражнений", `${n} exercises`)}
          </label>
        ))}
      </fieldset>
      <fieldset disabled={busy || operation !== null}>
        <legend>{t("Exercise formats")}</legend>
        {practicalFormats.map((exerciseType) => (
          <label className="inline-choice" key={exerciseType}>
            <input
              type="checkbox"
              checked={types.includes(exerciseType)}
              onChange={(e) =>
                setTypes(
                  e.target.checked
                    ? [...types, exerciseType]
                    : types.filter((v) => v !== exerciseType),
                )
              }
            />
            {t(exerciseType)}
          </label>
        ))}
      </fieldset>
      {preview.data && (
        <>
          <p>
            {preview.data.actualCount}
            {ui.availableAbout}
            {plural(Math.ceil(preview.data.estimatedSeconds / 60), "минута", "минуты", "минут", `${Math.ceil(preview.data.estimatedSeconds / 60)} minutes`)}
          </p>
          {preview.data.actualCount < count && <p>{t(messages.shortage)}</p>}
          {preview.data.englishFallback && (
            <p>{ui.englishContentWillBeUsedAsAFallback}</p>
          )}
          {preview.data.unavailableReason && (
            <p>
              {t(preview.data.unavailableReason)}{" "}
              <Link to="/learn/topics">{ui.exploreTopics}</Link>
            </p>
          )}
        </>
      )}
      <Button variant="default"
        className="primary-button"
        disabled={busy || !preview.data?.actualCount || !!existing.data?.length}
        onClick={() => void start()}
      >
        {busy
          ? ui.starting
          : `${operation ? ui.retryStart : t("Start")} ${plural(preview.data?.actualCount ?? 0, "упражнение", "упражнения", "упражнений", `${preview.data?.actualCount ?? ""} exercises`)}`}
      </Button>
    </section>
  );
}
function RoadmapWorkspace() {
  useLocale();
  const { id } = useParams();
  const state = useLoad(
    () => read<RoadmapView>(`learning/roadmaps/${id}`),
    id ?? "",
  );
  const [error, setError] = useState("");
  async function action(stage?: string, traversal?: string) {
    try {
      if (!state.data?.enrollment)
        await send("learning/roadmap-enrollments", {
          operationId: crypto.randomUUID(),
          roadmapVersionId: id,
        });
      else {
        const e = state.data.enrollment;
        await send(
          `learning/roadmap-enrollments/${e.id}`,
          {
            operationId: crypto.randomUUID(),
            paused: stage ? e.paused : !e.paused,
            stageId: stage,
            traversal,
          },
          e.versionToken,
          "PUT",
        );
      }
      state.reload();
    } catch (e) {
      setError((e as Error).message);
    }
  }
  return (
    <section className="learning-panel">
      <ErrorNotice error={state.error || error} />
      {state.data && (
        <>
          <h2>{state.data.roadmap.title}</h2>
          <p>{state.data.roadmap.description}</p>
          <Button variant="secondary" onClick={() => void action()}>
            {!state.data.enrollment
              ? ui.followThisRoadmap
              : state.data.enrollment.paused
                ? ui.resumeGuidance
                : ui.pauseGuidance}
          </Button>
          {state.data.stages.map((s) => (
            <article className="roadmap-stage" key={s.stage.id}>
              <small>
                {ui.stage}
                {s.stage.position + 1} · {t(s.traversal)}
              </small>
              <h3>
                <Link to={`/learn/topics/${s.stage.conceptId}`}>
                  {s.stage.title}
                </Link>
              </h3>
              <p>{t(s.evidenceStatus)}</p>
              <p>
                {s.evidence?.qualifyingFamilies ?? 0}/{s.stage.minimumFamilies}
                {ui.families}
                {s.evidence?.qualifyingSessions ?? 0}/{s.stage.minimumSessions}
                {ui.sessions}
                {Math.round(s.stage.minimumCorrectness * 100)}
                {ui.requiredObjectiveCorrectness}
              </p>
              <p>
                {s.availableFamilies}
                {
                  ui.qualifyingFamiliesAvailablePrerequisitesAreSuggestionsEveryStageIs
                }
              </p>
              <div className="learning-actions">
                <Link
                  to={`/practice/session-setup?roadmapStageId=${s.stage.id}&returnContext=${encodeURIComponent("/learn/roadmaps/" + id)}${state.data!.enrollment ? `&enrollmentId=${state.data!.enrollment.id}` : ""}`}
                >
                  {ui.practiceThisStage}
                </Link>
                {state.data!.enrollment && (
                  <>
                    <Button variant="secondary" onClick={() => void action(s.stage.id, "Visited")}>
                      {ui.markVisited}
                    </Button>
                    <Button variant="secondary" onClick={() => void action(s.stage.id, "Skipped")}>
                      {ui.skipInThisRoadmap}
                    </Button>
                  </>
                )}
              </div>
              {s.evidence?.observationIds.length ? (
                <Link
                  to={`/learn/topics/${s.stage.conceptId}?section=activity`}
                >
                  {ui.inspectSupportingActivity}
                </Link>
              ) : null}
            </article>
          ))}
        </>
      )}
    </section>
  );
}
export function Panel({ children }: { children: ReactNode }) {
  useLocale();
  return <section className="learning-panel">{children}</section>;
}
