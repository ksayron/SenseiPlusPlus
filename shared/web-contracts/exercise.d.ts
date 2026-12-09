export type ExerciseType =
  | "Flashcard"
  | "Prediction"
  | "MultipleChoice"
  | "Ordering"
  | "Matching"
  | "BugSpotting";
export type Block = {
  kind: string;
  text: string;
  language?: string;
  url?: string;
  alt?: string;
  items?: string[];
};
export type Choice = { id: string; text: string };
export type Answer = {
  selected: string[];
  pairs?: Record<string, string>;
  noIssue?: boolean;
};
export type Draft = { answer: Answer | null; note: string };
export type Feedback = {
  attemptId: string;
  resultId: string;
  score: number | null;
  selfReview: string | null;
  answer: Answer | null;
  note: string;
  assisted: boolean;
  answerAware: boolean;
  previousAttemptId: string | null;
  explanation: string;
  referenceAnswer: string;
  receivedAt: string;
};
export type Item = {
  id: string;
  exerciseVersionId: string;
  conceptId: string;
  position: number;
  type: ExerciseType;
  locale: string;
  prompt: Block[];
  interaction: {
    choices: Choice[];
    counterparts?: Choice[];
    multiple: boolean;
    oneToOne: boolean;
  };
  draft: Draft;
  outcome: "Answered" | "SelfReviewed" | "Skipped" | null;
  hintUsed: boolean;
  referenceUsed: boolean;
  revealed: boolean;
  hintCount: number;
  materialVersionId: string | null;
  feedback: Feedback[];
};
