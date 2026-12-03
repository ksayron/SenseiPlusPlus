using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Sensei.Host.Persistence.Migrations;

public partial class MaterialLocalizations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Rename in place: existing links, reading positions and pinned exercise IDs survive.
        migrationBuilder.Sql("""
            DROP TRIGGER curated_material_guard ON learning.material_versions;
            ALTER TABLE learning.material_concepts DROP CONSTRAINT "FK_material_concepts_material_versions_material_version_id";
            DROP INDEX learning."IX_material_concepts_material_version_id_concept_id";
            ALTER TABLE learning.material_versions RENAME TO material_localizations;
            ALTER TABLE learning.material_localizations RENAME CONSTRAINT "PK_material_versions" TO "PK_material_localizations";
            ALTER TABLE learning.material_localizations RENAME CONSTRAINT "FK_material_versions_concepts_concept_id" TO "FK_material_localizations_concepts_concept_id";
            ALTER TABLE learning.material_localizations RENAME CONSTRAINT "FK_material_versions_pack_versions_pack_version_id" TO "FK_material_localizations_pack_versions_pack_version_id";
            ALTER INDEX learning."IX_material_versions_concept_id" RENAME TO "IX_material_localizations_concept_id";
            ALTER INDEX learning."IX_material_versions_pack_version_id" RENAME TO "IX_material_localizations_pack_version_id";
            ALTER TABLE learning.events RENAME CONSTRAINT "FK_events_material_versions_material_version_id" TO "FK_events_material_localizations_material_version_id";
            ALTER TABLE learning.exercise_versions RENAME CONSTRAINT "FK_exercise_versions_material_versions_material_version_id" TO "FK_exercise_versions_material_localizations_material_version_id";
            ALTER TABLE learning.material_reading RENAME CONSTRAINT "FK_material_reading_material_versions_material_version_id" TO "FK_material_reading_material_localizations_material_version_id";
            CREATE TABLE learning.materials (id uuid NOT NULL CONSTRAINT "PK_materials" PRIMARY KEY, key varchar(240) NOT NULL);
            CREATE UNIQUE INDEX "IX_materials_key" ON learning.materials (key);
            ALTER TABLE learning.material_localizations ADD COLUMN material_id uuid;
            CREATE TEMP TABLE sensei_material_identity ON COMMIT DROP AS
            SELECT m.id AS localization_id, COALESCE(NULLIF(p.definition_json->>'materialKey',''), CASE p.key
            WHEN 'reading-csharp-01-01-program' THEN 'reading:csharp-01-01-program'
            WHEN 'reading-csharp-01-01-program-ru' THEN 'reading:csharp-01-01-program'
            WHEN 'reading-csharp-03-03-values' THEN 'reading:csharp-03-03-values'
            WHEN 'reading-csharp-03-03-values-ru' THEN 'reading:csharp-03-03-values'
            WHEN 'reading-csharp-16-01-await' THEN 'reading:csharp-16-01-await'
            WHEN 'reading-csharp-16-01-await-ru' THEN 'reading:csharp-16-01-await'
            WHEN 'reading-csharp-30-aspnet-03-02-lifetimes' THEN 'reading:csharp-30-aspnet-03-02-lifetimes'
            WHEN 'reading-csharp-30-aspnet-03-02-lifetimes-ru' THEN 'reading:csharp-30-aspnet-03-02-lifetimes'
            WHEN 'reading-csharp-02-01-variables' THEN 'reading:csharp-02-01-variables'
            WHEN 'reading-csharp-02-01-variables-ru' THEN 'reading:csharp-02-01-variables'
            WHEN 'reading-csharp-02-02-expressions' THEN 'reading:csharp-02-02-expressions'
            WHEN 'reading-csharp-02-02-expressions-ru' THEN 'reading:csharp-02-02-expressions'
            WHEN 'reading-csharp-02-03-conditions' THEN 'reading:csharp-02-03-conditions'
            WHEN 'reading-csharp-02-03-conditions-ru' THEN 'reading:csharp-02-03-conditions'
            WHEN 'reading-csharp-02-04-loops' THEN 'reading:csharp-02-04-loops'
            WHEN 'reading-csharp-02-04-loops-ru' THEN 'reading:csharp-02-04-loops'
            WHEN 'reading-csharp-02-05-arrays' THEN 'reading:csharp-02-05-arrays'
            WHEN 'reading-csharp-02-05-arrays-ru' THEN 'reading:csharp-02-05-arrays'
            WHEN 'reading-csharp-02-06-methods' THEN 'reading:csharp-02-06-methods'
            WHEN 'reading-csharp-02-06-methods-ru' THEN 'reading:csharp-02-06-methods'
            WHEN 'reading-csharp-02-07-parameters' THEN 'reading:csharp-02-07-parameters'
            WHEN 'reading-csharp-02-07-parameters-ru' THEN 'reading:csharp-02-07-parameters'
            WHEN 'reading-csharp-03-01-classes' THEN 'reading:csharp-03-01-classes'
            WHEN 'reading-csharp-03-01-classes-ru' THEN 'reading:csharp-03-01-classes'
            WHEN 'reading-csharp-03-02-properties' THEN 'reading:csharp-03-02-properties'
            WHEN 'reading-csharp-03-02-properties-ru' THEN 'reading:csharp-03-02-properties'
            WHEN 'reading-csharp-03-04-null' THEN 'reading:csharp-03-04-null'
            WHEN 'reading-csharp-03-04-null-ru' THEN 'reading:csharp-03-04-null'
            WHEN 'reading-csharp-03-05-namespaces' THEN 'reading:csharp-03-05-namespaces'
            WHEN 'reading-csharp-03-05-namespaces-ru' THEN 'reading:csharp-03-05-namespaces'
            WHEN 'reading-csharp-04-01-inheritance' THEN 'reading:csharp-04-01-inheritance'
            WHEN 'reading-csharp-04-01-inheritance-ru' THEN 'reading:csharp-04-01-inheritance'
            WHEN 'reading-csharp-04-02-generics' THEN 'reading:csharp-04-02-generics'
            WHEN 'reading-csharp-04-02-generics-ru' THEN 'reading:csharp-04-02-generics'
            WHEN 'reading-csharp-05-01-exceptions' THEN 'reading:csharp-05-01-exceptions'
            WHEN 'reading-csharp-05-01-exceptions-ru' THEN 'reading:csharp-05-01-exceptions'
            WHEN 'reading-csharp-06-01-lambdas' THEN 'reading:csharp-06-01-lambdas'
            WHEN 'reading-csharp-06-01-lambdas-ru' THEN 'reading:csharp-06-01-lambdas'
            WHEN 'reading-csharp-06-02-captures' THEN 'reading:csharp-06-02-captures'
            WHEN 'reading-csharp-06-02-captures-ru' THEN 'reading:csharp-06-02-captures'
            WHEN 'reading-csharp-07-01-contracts' THEN 'reading:csharp-07-01-contracts'
            WHEN 'reading-csharp-07-01-contracts-ru' THEN 'reading:csharp-07-01-contracts'
            WHEN 'reading-csharp-10-01-list' THEN 'reading:csharp-10-01-list'
            WHEN 'reading-csharp-10-01-list-ru' THEN 'reading:csharp-10-01-list'
            WHEN 'reading-csharp-10-02-dictionary' THEN 'reading:csharp-10-02-dictionary'
            WHEN 'reading-csharp-10-02-dictionary-ru' THEN 'reading:csharp-10-02-dictionary'
            WHEN 'reading-csharp-10-03-enumeration' THEN 'reading:csharp-10-03-enumeration'
            WHEN 'reading-csharp-10-03-enumeration-ru' THEN 'reading:csharp-10-03-enumeration'
            WHEN 'reading-csharp-17-01-queries' THEN 'reading:csharp-17-01-queries'
            WHEN 'reading-csharp-17-01-queries-ru' THEN 'reading:csharp-17-01-queries'
            WHEN 'reading-csharp-17-02-execution' THEN 'reading:csharp-17-02-execution'
            WHEN 'reading-csharp-17-02-execution-ru' THEN 'reading:csharp-17-02-execution'
            WHEN 'reading-csharp-16-02-errors' THEN 'reading:csharp-16-02-errors'
            WHEN 'reading-csharp-16-02-errors-ru' THEN 'reading:csharp-16-02-errors'
            WHEN 'reading-csharp-16-03-cancellation' THEN 'reading:csharp-16-03-cancellation'
            WHEN 'reading-csharp-16-03-cancellation-ru' THEN 'reading:csharp-16-03-cancellation'
            WHEN 'reading-csharp-14-01-shared-state' THEN 'reading:csharp-14-01-shared-state'
            WHEN 'reading-csharp-14-01-shared-state-ru' THEN 'reading:csharp-14-01-shared-state'
            WHEN 'reading-csharp-21-01-disposal' THEN 'reading:csharp-21-01-disposal'
            WHEN 'reading-csharp-21-01-disposal-ru' THEN 'reading:csharp-21-01-disposal'
            WHEN 'reading-csharp-30-aspnet-01-01-http' THEN 'reading:csharp-30-aspnet-01-01-http'
            WHEN 'reading-csharp-30-aspnet-01-01-http-ru' THEN 'reading:csharp-30-aspnet-01-01-http'
            WHEN 'reading-csharp-30-aspnet-01-02-middleware' THEN 'reading:csharp-30-aspnet-01-02-middleware'
            WHEN 'reading-csharp-30-aspnet-01-02-middleware-ru' THEN 'reading:csharp-30-aspnet-01-02-middleware'
            WHEN 'reading-csharp-30-aspnet-01-03-endpoints' THEN 'reading:csharp-30-aspnet-01-03-endpoints'
            WHEN 'reading-csharp-30-aspnet-01-03-endpoints-ru' THEN 'reading:csharp-30-aspnet-01-03-endpoints'
            WHEN 'reading-csharp-30-aspnet-03-01-registration' THEN 'reading:csharp-30-aspnet-03-01-registration'
            WHEN 'reading-csharp-30-aspnet-03-01-registration-ru' THEN 'reading:csharp-30-aspnet-03-01-registration'
            WHEN 'reading-csharp-40-efcore-01-01-context' THEN 'reading:csharp-40-efcore-01-01-context'
            WHEN 'reading-csharp-40-efcore-01-01-context-ru' THEN 'reading:csharp-40-efcore-01-01-context'
            WHEN 'reading-csharp-40-efcore-06-01-queries' THEN 'reading:csharp-40-efcore-06-01-queries'
            WHEN 'reading-csharp-40-efcore-06-01-queries-ru' THEN 'reading:csharp-40-efcore-06-01-queries'
            WHEN 'reading-csharp-40-efcore-06-02-tracking' THEN 'reading:csharp-40-efcore-06-02-tracking'
            WHEN 'reading-csharp-40-efcore-06-02-tracking-ru' THEN 'reading:csharp-40-efcore-06-02-tracking'
            WHEN 'reading-csharp-50-01-constraints' THEN 'reading:csharp-50-01-constraints'
            WHEN 'reading-csharp-50-01-constraints-ru' THEN 'reading:csharp-50-01-constraints'
            WHEN 'reading-csharp-50-02-transactions' THEN 'reading:csharp-50-02-transactions'
            WHEN 'reading-csharp-50-02-transactions-ru' THEN 'reading:csharp-50-02-transactions'
            WHEN 'reading-csharp-60-01-tests' THEN 'reading:csharp-60-01-tests'
            WHEN 'reading-csharp-60-01-tests-ru' THEN 'reading:csharp-60-01-tests'
            ELSE CASE WHEN p.id IS NOT NULL THEN 'pack:' || p.key ELSE 'material:' || m.id::text END END) AS material_key
            FROM learning.material_localizations m LEFT JOIN learning.pack_versions p ON p.id = m.pack_version_id;
            INSERT INTO learning.materials (id, key) SELECT md5('material-key:' || material_key)::uuid, material_key FROM sensei_material_identity GROUP BY material_key;
            UPDATE learning.material_localizations m SET material_id = parent.id FROM sensei_material_identity i JOIN learning.materials parent ON parent.key = i.material_key WHERE m.id = i.localization_id;
            ALTER TABLE learning.material_localizations ALTER COLUMN material_id SET NOT NULL;
            ALTER TABLE learning.material_localizations ALTER COLUMN material_id SET DEFAULT gen_random_uuid();
            CREATE INDEX "IX_material_localizations_material_id_locale" ON learning.material_localizations (material_id, locale);
            ALTER TABLE learning.material_localizations ADD CONSTRAINT "FK_material_localizations_materials_material_id" FOREIGN KEY (material_id) REFERENCES learning.materials(id) ON DELETE RESTRICT;
            ALTER TABLE learning.material_concepts RENAME COLUMN material_version_id TO material_id;
            UPDATE learning.material_concepts link SET material_id = localized.material_id FROM learning.material_localizations localized WHERE link.material_id = localized.id;
            DELETE FROM learning.material_concepts a USING learning.material_concepts b WHERE a.material_id = b.material_id AND a.concept_id = b.concept_id AND a.id > b.id;
            CREATE UNIQUE INDEX "IX_material_concepts_material_id_concept_id" ON learning.material_concepts (material_id, concept_id);
            ALTER TABLE learning.material_concepts ADD CONSTRAINT "FK_material_concepts_materials_material_id" FOREIGN KEY (material_id) REFERENCES learning.materials(id) ON DELETE CASCADE;
            INSERT INTO learning.material_concepts (id, material_id, concept_id)
            SELECT md5('material-concept:' || material_id::text || ':' || concept_id::text)::uuid, material_id, concept_id FROM learning.material_localizations
            GROUP BY material_id, concept_id ON CONFLICT (material_id,concept_id) DO NOTHING;
            CREATE FUNCTION learning.ensure_material_parent() RETURNS trigger LANGUAGE plpgsql AS $body$
            BEGIN
              INSERT INTO learning.materials(id,key) VALUES (NEW.material_id, 'material:' || NEW.material_id::text) ON CONFLICT(id) DO NOTHING;
              RETURN NEW;
            END $body$;
            CREATE TRIGGER ensure_material_parent BEFORE INSERT OR UPDATE OF material_id ON learning.material_localizations FOR EACH ROW EXECUTE FUNCTION learning.ensure_material_parent();
            CREATE FUNCTION learning.ensure_material_concept() RETURNS trigger LANGUAGE plpgsql AS $body$
            BEGIN
              IF NEW.pack_version_id IS NULL OR EXISTS(SELECT 1 FROM learning.pack_versions WHERE id=NEW.pack_version_id AND state='Published') THEN
                INSERT INTO learning.material_concepts(id,material_id,concept_id) VALUES(gen_random_uuid(),NEW.material_id,NEW.concept_id) ON CONFLICT(material_id,concept_id) DO NOTHING;
              END IF;
              RETURN NEW;
            END $body$;
            CREATE TRIGGER ensure_material_concept AFTER INSERT OR UPDATE OF material_id,concept_id ON learning.material_localizations FOR EACH ROW EXECUTE FUNCTION learning.ensure_material_concept();
            -- PL/pgSQL bodies contain textual table names; renaming a table does not rewrite them.
            DO $body$
            BEGIN
              EXECUTE replace(pg_get_functiondef('learning.guard_pack_publication()'::regprocedure), 'learning.material_versions', 'learning.material_localizations');
              EXECUTE replace(pg_get_functiondef('learning.guard_curated_member()'::regprocedure), 'learning.material_versions', 'learning.material_localizations');
            END $body$;
            CREATE FUNCTION learning.guard_material_localization() RETURNS trigger LANGUAGE plpgsql AS $body$
            BEGIN
              IF TG_OP = 'UPDATE' AND
                 (to_jsonb(NEW) - ARRAY['blocks_json','available']) IS NOT DISTINCT FROM
                 (to_jsonb(OLD) - ARRAY['blocks_json','available']) THEN RETURN NEW; END IF;
              IF TG_OP = 'DELETE' THEN
                IF OLD.pack_version_id IS NULL THEN RETURN OLD; END IF;
                RAISE EXCEPTION 'Pack material references are retained' USING ERRCODE='23514';
              END IF;
              IF TG_OP = 'UPDATE' AND (OLD.pack_version_id IS NOT NULL OR NEW.pack_version_id IS NOT NULL) THEN
                RAISE EXCEPTION 'Pack material identity is retained' USING ERRCODE='23514';
              END IF;
              IF NEW.pack_version_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM learning.pack_versions WHERE id=NEW.pack_version_id AND state='Draft' FOR UPDATE) THEN
                RAISE EXCEPTION 'Content cannot be added to a reviewed pack' USING ERRCODE='23514';
              END IF;
              RETURN NEW;
            END $body$;
            CREATE TRIGGER curated_material_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.material_localizations FOR EACH ROW EXECUTE FUNCTION learning.guard_material_localization();
            """);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER curated_material_guard ON learning.material_localizations;
            DROP FUNCTION learning.guard_material_localization();
            DROP TRIGGER ensure_material_concept ON learning.material_localizations;
            DROP FUNCTION learning.ensure_material_concept();
            DROP TRIGGER ensure_material_parent ON learning.material_localizations;
            DROP FUNCTION learning.ensure_material_parent();
            ALTER TABLE learning.material_concepts DROP CONSTRAINT "FK_material_concepts_materials_material_id";
            DROP INDEX learning."IX_material_concepts_material_id_concept_id";
            CREATE TEMP TABLE sensei_legacy_material_links ON COMMIT DROP AS SELECT md5('legacy-link:' || link.id::text || ':' || localized.id::text)::uuid AS id, localized.id AS material_version_id, link.concept_id FROM learning.material_concepts link JOIN learning.material_localizations localized ON localized.material_id=link.material_id;
            DELETE FROM learning.material_concepts;
            ALTER TABLE learning.material_concepts RENAME COLUMN material_id TO material_version_id;
            INSERT INTO learning.material_concepts(id,material_version_id,concept_id) SELECT id,material_version_id,concept_id FROM sensei_legacy_material_links;
            CREATE UNIQUE INDEX "IX_material_concepts_material_version_id_concept_id" ON learning.material_concepts(material_version_id,concept_id);
            ALTER TABLE learning.material_localizations DROP CONSTRAINT "FK_material_localizations_materials_material_id";
            DROP INDEX learning."IX_material_localizations_material_id_locale";
            ALTER TABLE learning.material_localizations DROP COLUMN material_id;
            DROP TABLE learning.materials;
            ALTER TABLE learning.material_localizations RENAME TO material_versions;
            ALTER TABLE learning.material_versions RENAME CONSTRAINT "PK_material_localizations" TO "PK_material_versions";
            ALTER TABLE learning.material_versions RENAME CONSTRAINT "FK_material_localizations_concepts_concept_id" TO "FK_material_versions_concepts_concept_id";
            ALTER TABLE learning.material_versions RENAME CONSTRAINT "FK_material_localizations_pack_versions_pack_version_id" TO "FK_material_versions_pack_versions_pack_version_id";
            ALTER INDEX learning."IX_material_localizations_concept_id" RENAME TO "IX_material_versions_concept_id";
            ALTER INDEX learning."IX_material_localizations_pack_version_id" RENAME TO "IX_material_versions_pack_version_id";
            ALTER TABLE learning.events RENAME CONSTRAINT "FK_events_material_localizations_material_version_id" TO "FK_events_material_versions_material_version_id";
            ALTER TABLE learning.exercise_versions RENAME CONSTRAINT "FK_exercise_versions_material_localizations_material_version_id" TO "FK_exercise_versions_material_versions_material_version_id";
            ALTER TABLE learning.material_reading RENAME CONSTRAINT "FK_material_reading_material_localizations_material_version_id" TO "FK_material_reading_material_versions_material_version_id";
            ALTER TABLE learning.material_concepts ADD CONSTRAINT "FK_material_concepts_material_versions_material_version_id" FOREIGN KEY(material_version_id) REFERENCES learning.material_versions(id) ON DELETE CASCADE;
            DO $body$
            BEGIN
              EXECUTE replace(pg_get_functiondef('learning.guard_pack_publication()'::regprocedure), 'learning.material_localizations', 'learning.material_versions');
              EXECUTE replace(pg_get_functiondef('learning.guard_curated_member()'::regprocedure), 'learning.material_localizations', 'learning.material_versions');
            END $body$;
            CREATE TRIGGER curated_material_guard BEFORE INSERT OR UPDATE OR DELETE ON learning.material_versions FOR EACH ROW EXECUTE FUNCTION learning.guard_curated_member();
            """);
    }
}
