import type { Concept } from "../types";
import type { ExerciseType, Block, Item } from "@sensei/web-contracts";
export type { ExerciseType, Block, Choice, Answer, Draft, Feedback, Item } from "@sensei/web-contracts";
export type Session = {
  id: string;
  state: "Active" | "Paused" | "Completed" | "EndedEarly";
  position: number;
  requestedCount: number;
  actualCount: number;
  returnContext: string;
  createdAt: string;
  versionToken: string;
  items: Item[];
};
export type Mutation = {
  outcomeId: string;
  receiptVersionToken: string;
  replayed: boolean;
  session: Session;
};
export type Setup = {
  count: number;
  conceptId?: string;
  roadmapStageId?: string;
  enrollmentId?: string;
  types?: ExerciseType[];
  locale: string;
  feedbackPolicy: "Immediate";
  returnContext: string;
};
export type Preview = {
  requestedCount: number;
  actualCount: number;
  estimatedSeconds: number;
  englishFallback: boolean;
  unavailableReason: string | null;
};
export type Topic = {
  concept: Concept;
  relations: { sourceId: string; targetId: string; kind: string }[];
  materialVersions: string[];
  availableFamilies: number;
};
export type Material = {
  id: string;
  conceptId: string;
  locale: string;
  schemaVersion: number;
  blocks: Block[];
};
export type Knowledge = {
  conceptId: string;
  familyCount: number;
  assistedCount: number;
  selfReviewCount: number;
  qualifyingFamilies: number;
  qualifyingSessions: number;
  correctness: number | null;
  observationIds: string[];
  nextPositiveReviewAt: string | null;
};
export type Goal = {
  id: string;
  intention: string;
  conceptIds: string[];
  roadmapVersionId: string | null;
  archived: boolean;
  versionToken: string;
};
export type Roadmap = {
  id: string;
  title: string;
  description: string;
  locale: string;
};
export type Enrollment = {
  id: string;
  roadmapVersionId: string;
  paused: boolean;
  currentStageId: string | null;
  versionToken: string;
};
export type RoadmapView = {
  roadmap: Roadmap;
  enrollment: Enrollment | null;
  stages: {
    stage: {
      id: string;
      conceptId: string;
      title: string;
      position: number;
      minimumFamilies: number;
      minimumSessions: number;
      minimumCorrectness: number;
    };
    traversal: string;
    evidenceStatus: string;
    evidence: Knowledge | null;
    availableFamilies: number;
  }[];
};
export type Activity = {
  id: string;
  kind: string;
  receivedAt: string;
  attemptId: string | null;
  sessionId: string | null;
};
export const exerciseTypes: ExerciseType[] = [
  "Flashcard",
  "Prediction",
  "MultipleChoice",
  "Ordering",
  "Matching",
  "BugSpotting",
];
