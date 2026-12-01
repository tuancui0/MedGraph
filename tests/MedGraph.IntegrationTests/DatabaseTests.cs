using MedGraph.Infrastructure.Persistence;
using MedGraph.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MedGraph.IntegrationTests;

/// <summary>Constraints and migrations exercised directly with SQL, bypassing application checks.</summary>
public class DatabaseTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("pgvector/pgvector:pg18").Build();

    public Task InitializeAsync() => _database.StartAsync();
    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    private MedGraphDbContext Context() => new(new DbContextOptionsBuilder<MedGraphDbContext>()
        .UseNpgsql(_database.GetConnectionString()).UseSnakeCaseNamingConvention().Options);

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private const string Now = "now(), now()";
    private static readonly string Author = "00000000-0000-0000-0000-00000000000a";
    private static readonly string Reviewer = "00000000-0000-0000-0000-00000000000b";

    private static string User(string id) => $"""
        INSERT INTO users (id, display_name, is_active, is_medical_reviewer, email_confirmed, phone_number_confirmed,
            two_factor_enabled, lockout_enabled, access_failed_count, created_at, updated_at)
        VALUES ('{id}', 'u', true, false, false, false, false, true, 0, {Now});
        """;

    private static string Id(int n) => $"00000000-0000-0000-0000-{n:D12}";

    private static string Item(int n, string name) => $"""
        INSERT INTO knowledge_items (id, knowledge_type_id, slug, canonical_name, normalized_name, created_by, created_at, updated_at)
        VALUES ('{Id(n)}', '{Id(1)}', '{name}', '{name}', '{name}', '{Author}', {Now});
        """;

    private static string Version(int n, int item, int number, string status, string approvedBy = "NULL", string published = "NULL") => $"""
        INSERT INTO knowledge_versions (id, knowledge_item_id, version_number, status, title, summary, content,
            content_schema_version, origin, search_title, search_summary, search_body, created_by, contributor_ids,
            approved_by, published_at, created_at, updated_at)
        VALUES ('{Id(n)}', '{Id(item)}', {number}, '{status}', 't', 's', '{"{}"}', 1, 'Human', 't', '', '', '{Author}',
            ARRAY['{Author}'::uuid], {approvedBy}, {published}, {Now});
        """;

    private static string Relation(int n, int source, int target, string status = "Draft", string approvedBy = "NULL") => $"""
        INSERT INTO knowledge_relations (id, source_item_id, target_item_id, relation_type_id, context_key, certainty,
            status, created_by, contributor_ids, approved_by, published_at, created_at, updated_at)
        VALUES ('{Id(n)}', '{Id(source)}', '{Id(target)}', '{Id(2)}', '', 'Established', '{status}', '{Author}',
            ARRAY['{Author}'::uuid], {approvedBy}, {(status == "Published" ? "now()" : "NULL")}, {Now});
        """;

    private async Task SeedAsync()
    {
        await ExecuteAsync(User(Author) + User(Reviewer) + $"""
            INSERT INTO knowledge_types (id, code, normalized_code, name, color_token, icon, is_active, created_at, updated_at)
            VALUES ('{Id(1)}', 'C', 'c', 'C', 'blue', 'circle', true, {Now});
            """ + Item(10, "one") + Item(11, "two"));
    }

    private async Task RefusedAsync(string constraint, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(sql));
        Assert.Equal(constraint, error.ConstraintName);
    }

    [Fact]
    public async Task The_database_itself_enforces_the_content_rules()
    {
        await using (var db = Context()) await db.Database.MigrateAsync();
        await SeedAsync();
        await ExecuteAsync($"""
            INSERT INTO relation_types (id, code, label, inverse_label, is_symmetric, color_token, is_active, created_at, updated_at)
            VALUES ('{Id(2)}', 'R', 'r', 'r', false, 'blue', true, {Now});
            """);
        var approved = $"'{Reviewer}'";

        await ExecuteAsync(Version(20, 10, 1, "Published", approved, "now()") + Version(21, 10, 2, "Draft"));
        await RefusedAsync("ix_knowledge_versions_one_published", Version(22, 10, 3, "Published", approved, "now()"));
        await RefusedAsync("ix_knowledge_versions_one_open", Version(23, 10, 3, "Submitted"));
        await RefusedAsync("ck_knowledge_versions_published_is_approved", Version(24, 11, 1, "Published"));
        await RefusedAsync("ck_knowledge_versions_independent_approval", Version(25, 11, 1, "Approved", $"'{Author}'"));
        await RefusedAsync("ck_knowledge_versions_status", Version(26, 11, 1, "Live"));

        await ExecuteAsync(Relation(30, 10, 11));
        await RefusedAsync("ix_knowledge_relations_one_open", Relation(31, 10, 11));
        await RefusedAsync("ck_knowledge_relations_no_self", Relation(32, 10, 10));
        await RefusedAsync("ck_knowledge_relations_published_is_approved", Relation(33, 11, 10, "Published"));
        await RefusedAsync("ck_knowledge_relations_independent_approval", Relation(34, 11, 10, "Approved", $"'{Author}'"));
        await RefusedAsync("fk_knowledge_relations_target", Relation(35, 11, 99));

        await RefusedAsync("ck_content_reviews_one_target", $"""
            INSERT INTO content_reviews (id, reviewer_id, decision, created_at, updated_at)
            VALUES ('{Id(40)}', '{Reviewer}', 'Claimed', {Now});
            """);
        await RefusedAsync("fk_knowledge_items_knowledge_versions_current_published_versio",
            $"UPDATE knowledge_items SET current_published_version_id = '{Id(98)}' WHERE id = '{Id(10)}'");
        // History cannot be orphaned.
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync($"DELETE FROM users WHERE id = '{Author}'"));
        await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync($"DELETE FROM knowledge_items WHERE id = '{Id(10)}'"));
    }

    [Fact]
    public async Task Existing_data_survives_upgrading_from_the_first_content_release()
    {
        await using var db = Context();
        var migrator = db.GetService<IMigrator>();
        var all = db.Database.GetMigrations().ToList();
        await migrator.MigrateAsync(all.Single(m => m.EndsWith("_Knowledge")));
        await SeedAsync();
        await ExecuteAsync(Version(20, 10, 1, "Published", $"'{Reviewer}'", "now()") + $"""
            UPDATE knowledge_items SET current_published_version_id = '{Id(20)}' WHERE id = '{Id(10)}';
            INSERT INTO content_reviews (id, knowledge_version_id, reviewer_id, decision, created_at, updated_at)
            VALUES ('{Id(40)}', '{Id(20)}', '{Reviewer}', 'Published', {Now});
            """);

        await db.Database.MigrateAsync();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(1, await db.ContentReviews.CountAsync(r => r.KnowledgeVersionId != null));
        Assert.Equal(1, await db.KnowledgeItems.CountAsync(i => i.CurrentPublishedVersionId != null));
        Assert.Equal(2, await db.Set<User>().CountAsync());
    }

    [Fact]
    public async Task The_model_has_no_changes_without_a_migration()
    {
        await using var db = Context();

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
