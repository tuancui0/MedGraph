import type { components } from './schema';

type S = components['schemas'];

export type Session = S['SessionDto'];
export type User = S['UserDto'];
export type AdminUser = S['AdminUserDto'];

export type Specialty = S['SpecialtyDto'];
export type Subject = S['SubjectDto'];
export type Chapter = S['ChapterDto'];
export type Topic = S['TopicDto'];

export type KnowledgeType = S['KnowledgeTypeDto'];
export type KnowledgeSummary = S['KnowledgeSummary'];
export type KnowledgeDetail = S['KnowledgeDetail'];
export type VersionDto = S['VersionDto'];
export type VersionStatus = S['VersionStatus'];
export type ManageKnowledge = S['ManageKnowledgeDto'];
export type Citation = S['Citation'];
export type CitationInput = S['CitationInput'];
export type Reference = S['ReferenceDto'];
export type ReferenceRequest = S['ReferenceRequest'];

export type GraphNode = S['GraphNode'];
export type GraphEdge = S['GraphEdge'];
export type GraphResponse = S['GraphResponse'];
export type GraphNodeDetail = S['GraphNodeDetail'];
export type GraphPath = S['GraphPath'];
export type RelationType = S['RelationTypeDto'];
export type RelationRow = S['RelationRow'];

export type QuizOverview = S['QuizOverview'];
export type ManageQuiz = S['ManageQuiz'];
export type QuestionType = S['QuestionType'];
export type QuestionInput = S['QuestionInput'];
export type AttemptView = S['AttemptView'];
export type AttemptQuestion = S['AttemptQuestion'];
export type ResultQuestion = S['ResultQuestion'];
export type AnswerResponse = S['AnswerResponse'];

export type Highlight = S['HighlightDto'];
export type Note = S['NoteDto'];
