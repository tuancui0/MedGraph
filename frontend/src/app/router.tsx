import { createBrowserRouter, type RouteObject } from 'react-router';
import { AppLayout, AuthLayout } from './layouts';
import { RequireRole, RootGate, RouteError, NotFoundPage } from './guards';

/** Each page is loaded when first visited. */
const page = <K extends string>(load: () => Promise<Record<K, React.ComponentType>>, name: K) => async () => ({
  Component: (await load())[name],
});

const auth = () => import('../features/auth/AuthPages');
const taxonomy = () => import('../features/taxonomy/TaxonomyPages');
const knowledge = () => import('../features/knowledge/LibraryPage');
const quizzes = () => import('../features/quizzes/QuizPages');
const unreviewed = () => import('../features/knowledge/UnreviewedPages');

const learnerRoutes: RouteObject[] = [
  { index: true, lazy: page(() => import('../features/dashboard/DashboardPage'), 'DashboardPage') },
  { path: 'specialties', lazy: page(taxonomy, 'SpecialtyExplorerPage') },
  { path: 'specialties/:idOrSlug', lazy: page(taxonomy, 'SpecialtyPage') },
  { path: 'subjects/:id', lazy: page(taxonomy, 'SubjectPage') },
  { path: 'chapters/:id', lazy: page(taxonomy, 'ChapterPage') },
  { path: 'topics/:id', lazy: page(taxonomy, 'TopicPage') },
  { path: 'knowledge', lazy: page(knowledge, 'LibraryPage') },
  { path: 'knowledge/:slug', lazy: page(() => import('../features/knowledge/LessonPage'), 'LessonPage') },
  { path: 'unreviewed', lazy: page(unreviewed, 'UnreviewedListPage') },
  { path: 'unreviewed/graph', lazy: page(() => import('../features/graph/UnreviewedGraphPage'), 'UnreviewedGraphPage') },
  { path: 'unreviewed/:id', lazy: page(unreviewed, 'UnreviewedLessonPage') },
  { path: 'graph', lazy: page(() => import('../features/graph/GraphExplorerPage'), 'GraphExplorerPage') },
  { path: 'quizzes', lazy: page(quizzes, 'QuizListPage') },
  { path: 'quizzes/attempts/:id', lazy: page(quizzes, 'AttemptPage') },
  { path: 'quizzes/attempts/:id/results', lazy: page(quizzes, 'AttemptPage') },
  { path: 'progress', lazy: page(() => import('../features/progress/ProgressPage'), 'ProgressPage') },
  { path: 'profile', lazy: page(() => import('../features/profile/ProfilePage'), 'ProfilePage') },
];

const manage = () => import('../features/manage/KnowledgeManagePages');
const quizManage = () => import('../features/manage/QuizManagePages');
const admin = () => import('../features/admin/AdminPages');

export const router = createBrowserRouter([
  {
    element: <AuthLayout />,
    errorElement: <RouteError />,
    children: [
      { path: 'login', lazy: page(auth, 'LoginPage') },
      { path: 'register', lazy: page(auth, 'RegisterPage') },
    ],
  },
  {
    element: <RootGate><AppLayout /></RootGate>,
    errorElement: <RouteError />,
    children: [
      ...learnerRoutes,
      {
        element: <RequireRole need="isAuthor" />,
        children: [
          { path: 'manage/knowledge', lazy: page(manage, 'KnowledgeManagePage') },
          { path: 'manage/knowledge/:id', lazy: page(() => import('../features/manage/KnowledgeEditorPage'), 'KnowledgeEditorPage') },
          { path: 'manage/specialties', lazy: page(() => import('../features/manage/SpecialtyManagePage'), 'SpecialtyManagePage') },
          { path: 'manage/references', lazy: page(() => import('../features/manage/ReferenceManagePage'), 'ReferenceManagePage') },
          { path: 'manage/relations', lazy: page(() => import('../features/manage/RelationManagePage'), 'RelationManagePage') },
          { path: 'manage/quizzes', lazy: page(quizManage, 'QuizManagePage') },
          { path: 'manage/quizzes/:id', lazy: page(quizManage, 'QuizEditorPage') },
        ],
      },
      {
        element: <RequireRole need="isReviewer" />,
        children: [
          { path: 'review', lazy: page(manage, 'ReviewQueuePage') },
          { path: 'review/bulk', lazy: page(() => import('../features/manage/BulkReviewPage'), 'BulkReviewPage') },
        ],
      },
      {
        element: <RequireRole need="isAdmin" />,
        children: [
          { path: 'admin', lazy: page(admin, 'AdminDashboardPage') },
          { path: 'admin/users', lazy: page(admin, 'UserManagementPage') },
          { path: 'admin/audit', lazy: page(admin, 'AuditLogPage') },
        ],
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]);
