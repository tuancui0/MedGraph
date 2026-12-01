# AGENTS.md – MEDGRAPH DEVELOPMENT RULES

## Project Context

MedGraph is a Medical Knowledge Graph Learning Platform.

## Mandatory Rules

1. Read this file before making code changes.
2. Read relevant project documentation before implementing a feature.
3. Follow the approved architecture.
4. Never modify database schema without updating EF Core migrations and documentation.
5. Never invent Graph Nexus APIs.
6. Never put business logic inside controllers.
7. Never duplicate existing components or services.
8. Never commit secrets or credentials.
9. Never use mock data as a replacement for real API integration in completed features.
10. Keep frontend and backend contracts synchronized.
11. Add tests for important business logic.
12. Update documentation when implementation changes system behavior.
13. Do not delete working features without explicit approval.
14. Do not introduce new dependencies without explaining why.
15. Do not mark tasks complete without verification.

## Development Workflow

For every task:

1. Inspect existing code.
2. Understand dependencies.
3. Write an implementation plan.
4. Identify files to change.
5. Implement incrementally.
6. Run tests.
7. Fix errors.
8. Verify the result.
9. Update documentation.
10. Report completed work and remaining issues.

## Medical Content Rules

1. Never fabricate medical facts or references.
2. Every published knowledge item must have traceable sources.
3. AI-generated content is not automatically approved.
4. Medical relationships require evidence and appropriate review.
5. Maintain content versions and review dates.
6. The platform is educational, not a diagnostic or treatment system.

## Git Rules

- Use meaningful branch names.
- Keep commits focused.
- Do not commit build artifacts or secrets.
- Do not force-push shared branches.
- Keep the main branch stable.

## Definition of Done

A task is complete only when:

- Implementation exists.
- Relevant tests pass.
- No critical runtime errors remain.
- API contracts are documented.
- UI behavior is verified where applicable.
- Documentation is updated.
