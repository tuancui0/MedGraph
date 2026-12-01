import js from '@eslint/js';
import reactHooks from 'eslint-plugin-react-hooks';
import globals from 'globals';
import tseslint from 'typescript-eslint';

export default tseslint.config(
  { ignores: ['dist', 'src/api/schema.d.ts', 'test-results', 'playwright-report'] },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  {
    files: ['**/*.{ts,tsx}'],
    languageOptions: { globals: globals.browser },
    plugins: { 'react-hooks': reactHooks },
    rules: {
      'react-hooks/rules-of-hooks': 'error',
      'react-hooks/exhaustive-deps': 'error',
    },
  },
  { files: ['e2e/**/*.{ts,mjs}', 'playwright.config.ts'], languageOptions: { globals: { ...globals.node, ...globals.browser } } },
  {
    // Only the Graph Adapter may know which graph library is used.
    files: ['src/**/*.{ts,tsx}'],
    ignores: ['src/features/graph/adapters/**'],
    rules: {
      'no-restricted-imports': ['error', { patterns: ['cytoscape', 'cytoscape-*'] }],
      'no-restricted-syntax': ['error', {
        selector: "JSXAttribute[name.name='dangerouslySetInnerHTML']",
        message: 'Render structured content with React elements instead of raw HTML.',
      }],
    },
  },
);
