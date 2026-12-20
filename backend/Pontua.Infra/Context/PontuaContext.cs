using Pontua.Domain.Enums;
using Pontua.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Pontua.Infra.Context;

/// <summary>
/// Contexto EF Core do Pontua (data-model.md). Princípio V: tabelas snake_case no plural, PK
/// <c>{entidade}_id</c> identity com constraint <c>{tabela}_pkey</c>, FKs <c>fk_{pai}_{filho}</c> com
/// <c>ClientSetNull</c>, instantes em <c>timestamp without time zone</c> (UTC), enums como <c>integer</c>.
/// </summary>
public class PontuaContext : DbContext
{
    private const string UTC_NOW_SQL = "(now() at time zone 'utc')";

    public const string USERS_EMAIL_INDEX = "ix_users_email";
    public const string USERS_GOOGLE_SUBJECT_INDEX = "ix_users_google_subject";
    public const string POSITIONS_COMPANY_NAME_INDEX = "ix_positions_company_name";

    /// <summary>Índice parcial <c>(company_id) WHERE archived_at IS NULL</c> para a contagem do limite de cargos (004).</summary>
    public const string POSITIONS_COMPANY_ACTIVE_INDEX = "ix_positions_company_active";
    public const string MEMBERS_COMPANY_USER_INDEX = "ix_members_company_user";
    public const string MEMBER_POSITIONS_MEMBER_DATE_INDEX = "ix_member_positions_member_effective_from";
    public const string SCHEDULES_POSITION_DATE_INDEX = "ix_schedules_position_effective_from";
    public const string SCHEDULES_MEMBER_DATE_INDEX = "ix_schedules_member_effective_from";
    public const string SCHEDULES_OWNER_CHECK = "schedules_owner_ck";
    public const string SCHEDULES_RECORDS_PUNCHES_CHECK = "schedules_records_punches_ck";
    public const string SCHEDULES_WEEKLY_MINUTES_CHECK = "schedules_weekly_minutes_ck";

    /// <summary>
    /// Índice único parcial <c>(company_id, lower(name)) WHERE deleted_at IS NULL</c>. Criado por SQL na migration
    /// <c>AddTeamsAndNoPunchPositions</c> (o EF não modela índice por expressão).
    /// </summary>
    public const string TEAMS_COMPANY_NAME_INDEX = "ix_teams_company_name";
    public const string TEAM_MEMBERS_ACTIVE_INDEX = "ix_team_members_active";
    public const string TEAM_MANAGERS_ACTIVE_INDEX = "ix_team_managers_active";
    public const string INVITATIONS_TOKEN_INDEX = "ix_invitations_token";
    public const string PUNCHES_COMPANY_NSR_INDEX = "ix_punches_company_nsr";
    public const string PUNCHES_MEMBER_CLIENT_INDEX = "ix_punches_member_client";
    /// <summary>
    /// Índice único parcial <c>(member_id, work_date) WHERE status IN (1, 2)</c>: no máximo uma justificativa aguardando
    /// ou aprovada por membro e dia (012, FR-007).
    /// </summary>
    public const string DAY_JUSTIFICATIONS_MEMBER_ACTIVE_INDEX = "ix_day_justifications_member_active";
    public const string DAY_JUSTIFICATIONS_PARTIAL_RANGE_CHECK = "ck_day_justifications_partial_range";
    /// <summary>
    /// Índice único <c>(company_id, lower(name))</c> das regiões (014). Criado por SQL na migration
    /// <c>AddCompanyHolidays</c> (o EF não modela índice por expressão).
    /// </summary>
    public const string REGIONS_COMPANY_NAME_INDEX = "ix_regions_company_name";
    /// <summary>Coerência entre abrangência, região e equipe do feriado (014).</summary>
    public const string HOLIDAYS_SCOPE_CHECK = "ck_holidays_scope";
    /// <summary>Índices únicos parciais por abrangência: um feriado por data e abrangência (014, FR-002).</summary>
    public const string HOLIDAYS_COMPANY_DATE_INDEX = "ix_holidays_company_date";
    public const string HOLIDAYS_REGION_DATE_INDEX = "ix_holidays_region_date";
    public const string HOLIDAYS_TEAM_DATE_INDEX = "ix_holidays_team_date";
    public const string INVITATIONS_MAX_USES_CHECK = "invitations_max_uses_ck";
    public const string COMPANY_SUBSCRIPTIONS_COMPANY_INDEX = "ix_company_subscriptions_company_id";

    // 005: pagamento pelo provedor.
    public const string BILLING_PROFILES_COMPANY_INDEX = "ix_company_billing_profiles_company_id";
    public const string PAYMENTS_PROVIDER_PAYMENT_INDEX = "ix_payments_provider_payment_id";

    /// <summary>Índice único parcial <c>(company_id) WHERE kind IN (1, 2) AND status = 1</c>: uma tentativa de troca pendente por empresa (FR-007).</summary>
    public const string PAYMENTS_COMPANY_PENDING_CHANGE_INDEX = "ix_payments_company_pending_change";
    public const string WEBHOOK_EVENTS_PROVIDER_EVENT_INDEX = "ix_payment_webhook_events_provider_event_id";

    /// <summary>008 (R-10): um cartão salvo por empresa.</summary>
    public const string SAVED_CARDS_COMPANY_INDEX = "ix_company_saved_cards_company_id";

    /// <summary>008 (R-05): a rotina diária da conciliação roda uma vez por dia.</summary>
    public const string RECONCILIATION_RUNS_DAILY_DATE_INDEX = "ix_payment_reconciliation_runs_daily_date";

    // 007: emails transacionais, validação de email e assistente de cadastro.
    public const string EMAIL_VERIFICATIONS_USER_CREATED_INDEX = "ix_email_verifications_user_created";
    public const string PASSWORD_RESETS_TOKEN_HASH_INDEX = "ix_password_resets_token_hash";
    public const string PASSWORD_RESETS_USER_CREATED_INDEX = "ix_password_resets_user_created";
    public const string EMAIL_MESSAGES_DEDUPE_KEY_INDEX = "ix_email_messages_dedupe_key";

    /// <summary>Índice parcial <c>(next_attempt_at) WHERE status IN (1, 2)</c>: varredura do dispatcher (pendentes e reservas vencidas).</summary>
    public const string EMAIL_MESSAGES_PENDING_INDEX = "ix_email_messages_pending";

    public PontuaContext(DbContextOptions<PontuaContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Position> Positions => Set<Position>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<MemberPosition> MemberPositions => Set<MemberPosition>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<TeamManager> TeamManagers => Set<TeamManager>();
    public DbSet<Schedule> Schedules => Set<Schedule>();
    public DbSet<ScheduleDay> ScheduleDays => Set<ScheduleDay>();
    public DbSet<SchedulePeriod> SchedulePeriods => Set<SchedulePeriod>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Punch> Punches => Set<Punch>();
    public DbSet<DayJustification> DayJustifications => Set<DayJustification>();
    public DbSet<Region> Regions => Set<Region>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<PunchStatusChange> PunchStatusChanges => Set<PunchStatusChange>();
    public DbSet<CompanySubscription> CompanySubscriptions => Set<CompanySubscription>();
    public DbSet<PlanChange> PlanChanges => Set<PlanChange>();
    public DbSet<CompanyBillingProfile> CompanyBillingProfiles => Set<CompanyBillingProfile>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();
    public DbSet<CompanySavedCard> CompanySavedCards => Set<CompanySavedCard>();
    public DbSet<PaymentReconciliationRun> PaymentReconciliationRuns => Set<PaymentReconciliationRun>();
    public DbSet<EmailVerification> EmailVerifications => Set<EmailVerification>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Princípio V / R-06: timestamp without time zone, sempre gravado e lido como UTC.
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>()
            .HaveColumnType("timestamp without time zone");
        configurationBuilder.Properties<DateTime?>()
            .HaveConversion<NullableUtcDateTimeConverter>()
            .HaveColumnType("timestamp without time zone");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureUsers(modelBuilder);
        ConfigureCompanies(modelBuilder);
        ConfigurePositions(modelBuilder);
        ConfigureMembers(modelBuilder);
        ConfigureMemberPositions(modelBuilder);
        ConfigureSchedules(modelBuilder);
        ConfigureTeams(modelBuilder);
        ConfigureInvitations(modelBuilder);
        ConfigurePunches(modelBuilder);
        ConfigureDayJustifications(modelBuilder);
        ConfigureHolidays(modelBuilder);
        ConfigurePunchStatusChanges(modelBuilder);
        ConfigureSubscriptions(modelBuilder);
        ConfigurePayments(modelBuilder);
        ConfigureEmails(modelBuilder);
    }

    private static void ConfigureUsers(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.UserId).HasName("users_pkey");
            entity.Property(e => e.UserId).HasColumnName("user_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
            entity.Property(e => e.PasswordHash).HasColumnName("password_hash").HasMaxLength(256);
            entity.Property(e => e.GoogleSubject).HasColumnName("google_subject").HasMaxLength(64);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Ignore(e => e.HasPassword);
            entity.Ignore(e => e.HasGoogle);

            // 007: validação de email, versão de sessão e assistente de cadastro.
            entity.Property(e => e.EmailVerifiedAt).HasColumnName("email_verified_at");
            entity.Property(e => e.EmailVerificationRequired).HasColumnName("email_verification_required").HasDefaultValue(false);
            entity.Property(e => e.SessionVersion).HasColumnName("session_version").HasDefaultValue(1);
            entity.Property(e => e.OnboardingCompletedAt).HasColumnName("onboarding_completed_at");
            entity.Property(e => e.OnboardingCompanyId).HasColumnName("onboarding_company_id");
            entity.Property(e => e.WelcomeEmailSentAt).HasColumnName("welcome_email_sent_at");
            entity.Ignore(e => e.IsEmailVerificationPending);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.OnboardingCompanyId)
                .HasConstraintName("fk_company_user_onboarding").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasIndex(e => e.OnboardingCompanyId).HasFilter("onboarding_company_id IS NOT NULL")
                .HasDatabaseName("ix_users_onboarding_company_id");

            entity.HasIndex(e => e.Email).IsUnique().HasDatabaseName(USERS_EMAIL_INDEX);
            entity.HasIndex(e => e.GoogleSubject).IsUnique()
                .HasFilter("google_subject IS NOT NULL").HasDatabaseName(USERS_GOOGLE_SUBJECT_INDEX);
        });
    }

    private static void ConfigureCompanies(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Company>(entity =>
        {
            entity.ToTable("companies");
            entity.HasKey(e => e.CompanyId).HasName("companies_pkey");
            entity.Property(e => e.CompanyId).HasColumnName("company_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(160).IsRequired();
            entity.Property(e => e.Document).HasColumnName("document").HasMaxLength(20);
            entity.Property(e => e.TimeZone).HasColumnName("time_zone").HasMaxLength(64).IsRequired()
                .HasDefaultValue(Company.DEFAULT_TIME_ZONE);
            entity.Property(e => e.ManualRetroDays).HasColumnName("manual_retro_days")
                .HasDefaultValue(Company.DEFAULT_MANUAL_RETRO_DAYS).HasSentinel(0);
            entity.Property(e => e.OwnerUserId).HasColumnName("owner_user_id");
            entity.Property(e => e.LastNsr).HasColumnName("last_nsr").HasDefaultValue(0L);
            entity.Property(e => e.TeamsMigrationNotice).HasColumnName("teams_migration_notice").HasDefaultValue(false);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);

            entity.HasOne<User>().WithMany().HasForeignKey(e => e.OwnerUserId)
                .HasConstraintName("fk_user_company").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasIndex(e => e.OwnerUserId).HasDatabaseName("ix_companies_owner_user_id");
        });
    }

    private static void ConfigurePositions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Position>(entity =>
        {
            entity.ToTable("positions");
            entity.HasKey(e => e.PositionId).HasName("positions_pkey");
            entity.Property(e => e.PositionId).HasColumnName("position_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(80).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.ArchivedAt).HasColumnName("archived_at");
            entity.Property(e => e.ArchivedByUserId).HasColumnName("archived_by_user_id");
            entity.Ignore(e => e.IsArchived);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_position").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ArchivedByUserId)
                .HasConstraintName("fk_user_position_archived").OnDelete(DeleteBehavior.ClientSetNull);
            // A unicidade do nome vale também para cargos arquivados (data-model › Adendo de cargos).
            entity.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique().HasDatabaseName(POSITIONS_COMPANY_NAME_INDEX);
            entity.HasIndex(e => e.CompanyId).HasFilter("archived_at IS NULL").HasDatabaseName(POSITIONS_COMPANY_ACTIVE_INDEX);
            entity.HasIndex(e => e.ArchivedByUserId).HasFilter("archived_by_user_id IS NOT NULL")
                .HasDatabaseName("ix_positions_archived_by_user_id");
        });
    }

    private static void ConfigureMembers(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Member>(entity =>
        {
            entity.ToTable("members");
            entity.HasKey(e => e.MemberId).HasName("members_pkey");
            entity.Property(e => e.MemberId).HasColumnName("member_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>()
                .HasDefaultValue(MemberStatus.Active).HasSentinel((MemberStatus)0);
            entity.Property(e => e.JoinedAt).HasColumnName("joined_at");
            entity.Property(e => e.ActiveSince).HasColumnName("active_since").HasColumnType("date");
            entity.Property(e => e.DeactivatedAt).HasColumnName("deactivated_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Ignore(e => e.IsActive);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_member").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_member").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.CompanyId, e.UserId }).IsUnique().HasDatabaseName(MEMBERS_COMPANY_USER_INDEX);
            entity.HasIndex(e => e.UserId).HasDatabaseName("ix_members_user_id");
        });
    }

    private static void ConfigureMemberPositions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MemberPosition>(entity =>
        {
            entity.ToTable("member_positions");
            entity.HasKey(e => e.MemberPositionId).HasName("member_positions_pkey");
            entity.Property(e => e.MemberPositionId).HasColumnName("member_position_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.MemberId).HasColumnName("member_id");
            entity.Property(e => e.PositionId).HasColumnName("position_id");
            entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from").HasColumnType("date");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);

            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.MemberId)
                .HasConstraintName("fk_member_member_position").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.Position).WithMany().HasForeignKey(e => e.PositionId)
                .HasConstraintName("fk_position_member_position").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_user_member_position").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.MemberId, e.EffectiveFrom }).IsUnique()
                .HasDatabaseName(MEMBER_POSITIONS_MEMBER_DATE_INDEX);
            entity.HasIndex(e => e.PositionId).HasDatabaseName("ix_member_positions_position_id");
            entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("ix_member_positions_created_by_user_id");
        });
    }

    private static void ConfigureSchedules(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Schedule>(entity =>
        {
            entity.ToTable("schedules", table =>
            {
                table.HasCheckConstraint(SCHEDULES_OWNER_CHECK, "(position_id IS NULL) <> (member_id IS NULL)");
                // Só jornada de cargo pode deixar de registrar ponto (R-01).
                table.HasCheckConstraint(SCHEDULES_RECORDS_PUNCHES_CHECK, "records_punches OR position_id IS NOT NULL");
                // Carga semanal 1–10080; 0 só em versão sem ponto ou que volta à jornada do cargo (inherits_position).
                table.HasCheckConstraint(SCHEDULES_WEEKLY_MINUTES_CHECK,
                    "inherits_position OR (records_punches AND weekly_minutes BETWEEN 1 AND 10080) OR (NOT records_punches AND weekly_minutes = 0)");
            });
            entity.HasKey(e => e.ScheduleId).HasName("schedules_pkey");
            entity.Property(e => e.ScheduleId).HasColumnName("schedule_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.PositionId).HasColumnName("position_id");
            entity.Property(e => e.MemberId).HasColumnName("member_id");
            entity.Property(e => e.InheritsPosition).HasColumnName("inherits_position").HasDefaultValue(false);
            entity.Property(e => e.Mode).HasColumnName("mode").HasConversion<int>()
                .HasDefaultValue(ScheduleMode.Weekly).HasSentinel((ScheduleMode)0);
            entity.Property(e => e.WeeklyMinutes).HasColumnName("weekly_minutes");
            entity.Property(e => e.RecordsPunches).HasColumnName("records_punches").HasDefaultValue(true).HasSentinel(true);
            entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from").HasColumnType("date");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_schedule").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Position>().WithMany().HasForeignKey(e => e.PositionId)
                .HasConstraintName("fk_position_schedule").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.MemberId)
                .HasConstraintName("fk_member_schedule").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_user_schedule").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasMany(e => e.Days).WithOne().HasForeignKey(d => d.ScheduleId)
                .HasConstraintName("fk_schedule_schedule_day").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasMany(e => e.Periods).WithOne().HasForeignKey(p => p.ScheduleId)
                .HasConstraintName("fk_schedule_schedule_period").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.PositionId, e.EffectiveFrom }).IsUnique()
                .HasFilter("position_id IS NOT NULL").HasDatabaseName(SCHEDULES_POSITION_DATE_INDEX);
            entity.HasIndex(e => new { e.MemberId, e.EffectiveFrom }).IsUnique()
                .HasFilter("member_id IS NOT NULL").HasDatabaseName(SCHEDULES_MEMBER_DATE_INDEX);
            entity.HasIndex(e => e.CompanyId).HasDatabaseName("ix_schedules_company_id");
            entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("ix_schedules_created_by_user_id");
        });

        modelBuilder.Entity<ScheduleDay>(entity =>
        {
            entity.ToTable("schedule_days");
            entity.HasKey(e => e.ScheduleDayId).HasName("schedule_days_pkey");
            entity.Property(e => e.ScheduleDayId).HasColumnName("schedule_day_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.ScheduleId).HasColumnName("schedule_id");
            entity.Property(e => e.DayOfWeek).HasColumnName("day_of_week").HasConversion<int>();
            entity.Property(e => e.DailyMinutes).HasColumnName("daily_minutes");

            entity.HasIndex(e => new { e.ScheduleId, e.DayOfWeek }).IsUnique()
                .HasDatabaseName("ix_schedule_days_schedule_day_of_week");
        });

        modelBuilder.Entity<SchedulePeriod>(entity =>
        {
            entity.ToTable("schedule_periods");
            entity.HasKey(e => e.SchedulePeriodId).HasName("schedule_periods_pkey");
            entity.Property(e => e.SchedulePeriodId).HasColumnName("schedule_period_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.ScheduleId).HasColumnName("schedule_id");
            entity.Property(e => e.DayOfWeek).HasColumnName("day_of_week").HasConversion<int?>();
            entity.Property(e => e.Sequence).HasColumnName("sequence");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(40).IsRequired();
            entity.Property(e => e.ExpectedTime).HasColumnName("expected_time").HasColumnType("time without time zone");

            // day_of_week é nulo no modo semanal: NULLS NOT DISTINCT (PostgreSQL 15+) mantém a unicidade da sequência.
            entity.HasIndex(e => new { e.ScheduleId, e.DayOfWeek, e.Sequence }).IsUnique()
                .AreNullsDistinct(false).HasDatabaseName("ix_schedule_periods_schedule_day_sequence");
        });
    }

    private static void ConfigureTeams(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Team>(entity =>
        {
            entity.ToTable("teams");
            entity.HasKey(e => e.TeamId).HasName("teams_pkey");
            entity.Property(e => e.TeamId).HasColumnName("team_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(Team.NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.Property(e => e.DeletedByUserId).HasColumnName("deleted_by_user_id");
            entity.Ignore(e => e.IsDeleted);
            entity.Property(e => e.RegionId).HasColumnName("region_id"); // 014

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_team").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_user_team").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.DeletedByUserId)
                .HasConstraintName("fk_user_team_deleted").OnDelete(DeleteBehavior.ClientSetNull);

            // ix_teams_company_name (único, (company_id, lower(name)), deleted_at IS NULL) é criado por SQL na migration.
            entity.HasIndex(e => e.CompanyId).HasDatabaseName("ix_teams_company_id");
            entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("ix_teams_created_by_user_id");
            entity.HasIndex(e => e.DeletedByUserId).HasDatabaseName("ix_teams_deleted_by_user_id");
            entity.HasOne<Region>().WithMany().HasForeignKey(e => e.RegionId)
                .HasConstraintName("fk_region_team").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasIndex(e => e.RegionId).HasDatabaseName("ix_teams_region_id");
        });

        modelBuilder.Entity<TeamMember>(entity =>
        {
            entity.ToTable("team_members");
            entity.HasKey(e => e.TeamMemberId).HasName("team_members_pkey");
            entity.Property(e => e.TeamMemberId).HasColumnName("team_member_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.TeamId).HasColumnName("team_id");
            entity.Property(e => e.MemberId).HasColumnName("member_id");
            entity.Property(e => e.AddedAt).HasColumnName("added_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.AddedByUserId).HasColumnName("added_by_user_id");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.RemovedByUserId).HasColumnName("removed_by_user_id");
            entity.Ignore(e => e.IsActive);

            entity.HasOne(e => e.Team).WithMany().HasForeignKey(e => e.TeamId)
                .HasConstraintName("fk_team_team_member").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.MemberId)
                .HasConstraintName("fk_member_team_member").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.AddedByUserId)
                .HasConstraintName("fk_user_team_member").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.RemovedByUserId)
                .HasConstraintName("fk_user_team_member_removed").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.TeamId, e.MemberId }).IsUnique()
                .HasFilter("removed_at IS NULL").HasDatabaseName(TEAM_MEMBERS_ACTIVE_INDEX);
            entity.HasIndex(e => e.MemberId).HasFilter("removed_at IS NULL").HasDatabaseName("ix_team_members_member");
            entity.HasIndex(e => e.AddedByUserId).HasDatabaseName("ix_team_members_added_by_user_id");
            entity.HasIndex(e => e.RemovedByUserId).HasDatabaseName("ix_team_members_removed_by_user_id");
        });

        modelBuilder.Entity<TeamManager>(entity =>
        {
            entity.ToTable("team_managers");
            entity.HasKey(e => e.TeamManagerId).HasName("team_managers_pkey");
            entity.Property(e => e.TeamManagerId).HasColumnName("team_manager_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.TeamId).HasColumnName("team_id");
            entity.Property(e => e.MemberId).HasColumnName("member_id");
            entity.Property(e => e.AssignedAt).HasColumnName("assigned_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.AssignedByUserId).HasColumnName("assigned_by_user_id");
            entity.Property(e => e.RemovedAt).HasColumnName("removed_at");
            entity.Property(e => e.RemovedByUserId).HasColumnName("removed_by_user_id");
            entity.Ignore(e => e.IsActive);

            entity.HasOne(e => e.Team).WithMany().HasForeignKey(e => e.TeamId)
                .HasConstraintName("fk_team_team_manager").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.MemberId)
                .HasConstraintName("fk_member_team_manager").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssignedByUserId)
                .HasConstraintName("fk_user_team_manager").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.RemovedByUserId)
                .HasConstraintName("fk_user_team_manager_removed").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.TeamId, e.MemberId }).IsUnique()
                .HasFilter("removed_at IS NULL").HasDatabaseName(TEAM_MANAGERS_ACTIVE_INDEX);
            entity.HasIndex(e => e.MemberId).HasFilter("removed_at IS NULL").HasDatabaseName("ix_team_managers_member");
            entity.HasIndex(e => e.AssignedByUserId).HasDatabaseName("ix_team_managers_assigned_by_user_id");
            entity.HasIndex(e => e.RemovedByUserId).HasDatabaseName("ix_team_managers_removed_by_user_id");
        });
    }

    private static void ConfigureInvitations(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Invitation>(entity =>
        {
            entity.ToTable("invitations", table =>
                table.HasCheckConstraint(INVITATIONS_MAX_USES_CHECK, "max_uses BETWEEN 1 AND 500"));
            entity.HasKey(e => e.InvitationId).HasName("invitations_pkey");
            entity.Property(e => e.InvitationId).HasColumnName("invitation_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.PositionId).HasColumnName("position_id");
            entity.Property(e => e.TeamId).HasColumnName("team_id");
            entity.Property(e => e.Token).HasColumnName("token").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.AcceptedCount).HasColumnName("accepted_count").HasDefaultValue(0);
            entity.Property(e => e.MaxUses).HasColumnName("max_uses").HasDefaultValue(1);
            entity.Ignore(e => e.RemainingUses);
            entity.Ignore(e => e.IsExhausted);
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.InviteeEmail).HasColumnName("invitee_email").HasMaxLength(254); // 007
            entity.Property(e => e.EmailSentAt).HasColumnName("email_sent_at");                   // 007

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_invitation").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Position>().WithMany().HasForeignKey(e => e.PositionId)
                .HasConstraintName("fk_position_invitation").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_user_invitation").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Team>().WithMany().HasForeignKey(e => e.TeamId)
                .HasConstraintName("fk_team_invitation").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.Token).IsUnique().HasDatabaseName(INVITATIONS_TOKEN_INDEX);
            entity.HasIndex(e => new { e.CompanyId, e.CreatedAt }).HasDatabaseName("ix_invitations_company_created_at");
            entity.HasIndex(e => e.PositionId).HasDatabaseName("ix_invitations_position_id");
            entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("ix_invitations_created_by_user_id");
            entity.HasIndex(e => e.TeamId).HasFilter("team_id IS NOT NULL").HasDatabaseName("ix_invitations_team_id");
        });
    }

    /// <summary>
    /// Justificativas de dia (012, data-model.md). Tipo e status como <c>integer</c> (como os demais enums); o status é
    /// token de concorrência (transições condicionadas ao status lido).
    /// </summary>
    private static void ConfigureDayJustifications(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DayJustification>(entity =>
        {
            entity.ToTable("day_justifications", table =>
                // 013: intervalo parcial — ambos ou nenhum; fim depois do início.
                table.HasCheckConstraint(DAY_JUSTIFICATIONS_PARTIAL_RANGE_CHECK,
                    "(start_time IS NULL) = (end_time IS NULL) AND (start_time IS NULL OR end_time > start_time)"));
            entity.HasKey(e => e.DayJustificationId).HasName("day_justifications_pkey");
            entity.Property(e => e.DayJustificationId).HasColumnName("day_justification_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.MemberId).HasColumnName("member_id");
            entity.Property(e => e.WorkDate).HasColumnName("work_date").HasColumnType("date");
            entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>();
            entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(DayJustification.NOTE_MAX_LENGTH);
            // 013: parte do dia (horário local); ambas nulas = dia inteiro.
            entity.Property(e => e.StartTime).HasColumnName("start_time").HasColumnType("time");
            entity.Property(e => e.EndTime).HasColumnName("end_time").HasColumnType("time");
            entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsConcurrencyToken();
            entity.Property(e => e.CreatedByMemberId).HasColumnName("created_by_member_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.ReviewedByMemberId).HasColumnName("reviewed_by_member_id");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.Property(e => e.ReviewNote).HasColumnName("review_note").HasMaxLength(DayJustification.NOTE_MAX_LENGTH);
            entity.Ignore(e => e.IsActive);
            entity.Ignore(e => e.IsPartial);
            entity.Ignore(e => e.PartialMinutes);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_day_justification").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.MemberId)
                .HasConstraintName("fk_member_day_justification").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.CreatedByMemberId)
                .HasConstraintName("fk_member_day_justification_created").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.ReviewedByMemberId)
                .HasConstraintName("fk_member_day_justification_reviewed").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.MemberId, e.WorkDate }).IsUnique()
                .HasFilter("status IN (1, 2)").HasDatabaseName(DAY_JUSTIFICATIONS_MEMBER_ACTIVE_INDEX);
            entity.HasIndex(e => new { e.CompanyId, e.WorkDate }).HasDatabaseName("ix_day_justifications_company_work_date");
            entity.HasIndex(e => e.CreatedByMemberId).HasDatabaseName("ix_day_justifications_created_by_member_id");
            entity.HasIndex(e => e.ReviewedByMemberId).HasDatabaseName("ix_day_justifications_reviewed_by_member_id");
        });
    }

    /// <summary>
    /// Regiões e feriados da empresa (014, data-model.md). Abrangência como <c>integer</c>; check de coerência
    /// abrangência × região × equipe e índices únicos parciais por abrangência (FR-002). Remoção física.
    /// </summary>
    private static void ConfigureHolidays(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Region>(entity =>
        {
            entity.ToTable("regions");
            entity.HasKey(e => e.RegionId).HasName("regions_pkey");
            entity.Property(e => e.RegionId).HasColumnName("region_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(Region.NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_region").OnDelete(DeleteBehavior.ClientSetNull);

            // ix_regions_company_name (único, (company_id, lower(name))) é criado por SQL na migration.
            entity.HasIndex(e => e.CompanyId).HasDatabaseName("ix_regions_company_id");
        });

        modelBuilder.Entity<Holiday>(entity =>
        {
            entity.ToTable("holidays", table =>
                table.HasCheckConstraint(HOLIDAYS_SCOPE_CHECK,
                    "(scope = 1 AND region_id IS NULL AND team_id IS NULL)"
                    + " OR (scope = 2 AND region_id IS NOT NULL AND team_id IS NULL)"
                    + " OR (scope = 3 AND region_id IS NULL AND team_id IS NOT NULL)"));
            entity.HasKey(e => e.HolidayId).HasName("holidays_pkey");
            entity.Property(e => e.HolidayId).HasColumnName("holiday_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Date).HasColumnName("date").HasColumnType("date");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(Holiday.NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Scope).HasColumnName("scope").HasConversion<int>();
            entity.Property(e => e.RegionId).HasColumnName("region_id");
            entity.Property(e => e.TeamId).HasColumnName("team_id");
            entity.Property(e => e.NationalKey).HasColumnName("national_key").HasMaxLength(Holiday.NATIONAL_KEY_MAX_LENGTH);
            entity.Property(e => e.CreatedByMemberId).HasColumnName("created_by_member_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Ignore(e => e.IsNational);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_holiday").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.Region).WithMany().HasForeignKey(e => e.RegionId)
                .HasConstraintName("fk_region_holiday").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.Team).WithMany().HasForeignKey(e => e.TeamId)
                .HasConstraintName("fk_team_holiday").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.CreatedByMemberId)
                .HasConstraintName("fk_member_holiday_created").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.CompanyId, e.Date }).IsUnique()
                .HasFilter("scope = 1").HasDatabaseName(HOLIDAYS_COMPANY_DATE_INDEX);
            entity.HasIndex(e => new { e.CompanyId, e.Date, e.RegionId }).IsUnique()
                .HasFilter("scope = 2").HasDatabaseName(HOLIDAYS_REGION_DATE_INDEX);
            entity.HasIndex(e => new { e.CompanyId, e.Date, e.TeamId }).IsUnique()
                .HasFilter("scope = 3").HasDatabaseName(HOLIDAYS_TEAM_DATE_INDEX);
            entity.HasIndex(e => e.RegionId).HasDatabaseName("ix_holidays_region_id");
            entity.HasIndex(e => e.TeamId).HasDatabaseName("ix_holidays_team_id");
            entity.HasIndex(e => e.CreatedByMemberId).HasDatabaseName("ix_holidays_created_by_member_id");
        });
    }

    private static void ConfigurePunches(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Punch>(entity =>
        {
            entity.ToTable("punches");
            entity.HasKey(e => e.PunchId).HasName("punches_pkey");
            entity.Property(e => e.PunchId).HasColumnName("punch_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.MemberId).HasColumnName("member_id");
            entity.Property(e => e.Nsr).HasColumnName("nsr");
            entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<int>();
            entity.Property(e => e.PunchedAt).HasColumnName("punched_at");
            entity.Property(e => e.WorkDate).HasColumnName("work_date").HasColumnType("date");
            entity.Property(e => e.ReceivedAt).HasColumnName("received_at");
            entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>();
            entity.Property(e => e.PendingReason).HasColumnName("pending_reason").HasConversion<int?>();
            entity.Property(e => e.Justification).HasColumnName("justification").HasMaxLength(Punch.JUSTIFICATION_MAX_LENGTH);
            entity.Property(e => e.ReplacesPunchId).HasColumnName("replaces_punch_id");
            entity.Property(e => e.ClientId).HasColumnName("client_id").HasColumnType("uuid");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Ignore(e => e.CountsAsWorked);
            entity.Ignore(e => e.IsEffective);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_punch").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Member>().WithMany().HasForeignKey(e => e.MemberId)
                .HasConstraintName("fk_member_punch").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Punch>().WithMany().HasForeignKey(e => e.ReplacesPunchId)
                .HasConstraintName("fk_punch_punch").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_user_punch").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.CompanyId, e.Nsr }).IsUnique().HasDatabaseName(PUNCHES_COMPANY_NSR_INDEX);
            entity.HasIndex(e => new { e.CompanyId, e.WorkDate }).HasDatabaseName("ix_punches_company_work_date");
            entity.HasIndex(e => new { e.MemberId, e.WorkDate }).HasDatabaseName("ix_punches_member_work_date");
            entity.HasIndex(e => new { e.CompanyId, e.Status }).HasFilter("status = 2")
                .HasDatabaseName("ix_punches_company_pending");
            entity.HasIndex(e => new { e.MemberId, e.ClientId }).IsUnique()
                .HasFilter("client_id IS NOT NULL").HasDatabaseName(PUNCHES_MEMBER_CLIENT_INDEX);
            entity.HasIndex(e => e.ReplacesPunchId).HasFilter("replaces_punch_id IS NOT NULL")
                .HasDatabaseName("ix_punches_replaces_punch_id");
            entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("ix_punches_created_by_user_id");
        });
    }

    private static void ConfigurePunchStatusChanges(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PunchStatusChange>(entity =>
        {
            entity.ToTable("punch_status_changes");
            entity.HasKey(e => e.PunchStatusChangeId).HasName("punch_status_changes_pkey");
            entity.Property(e => e.PunchStatusChangeId).HasColumnName("punch_status_change_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.PunchId).HasColumnName("punch_id");
            entity.Property(e => e.FromStatus).HasColumnName("from_status").HasConversion<int?>();
            entity.Property(e => e.ToStatus).HasColumnName("to_status").HasConversion<int>();
            entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(500);
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");

            entity.HasOne<Punch>().WithMany().HasForeignKey(e => e.PunchId)
                .HasConstraintName("fk_punch_punch_status_change").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId)
                .HasConstraintName("fk_user_punch_status_change").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.PunchId).HasDatabaseName("ix_punch_status_changes_punch_id");
            entity.HasIndex(e => e.ChangedByUserId).HasDatabaseName("ix_punch_status_changes_changed_by_user_id");
        });
    }

    /// <summary>
    /// Assinatura 1:1 da empresa e histórico de trocas de plano (004, data-model.md). Enums do plano como
    /// <c>smallint</c>; valores em centavos (<c>int</c>).
    /// </summary>
    private static void ConfigureSubscriptions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CompanySubscription>(entity =>
        {
            entity.ToTable("company_subscriptions");
            entity.HasKey(e => e.CompanySubscriptionId).HasName("company_subscriptions_pkey");
            entity.Property(e => e.CompanySubscriptionId).HasColumnName("company_subscription_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Plan).HasColumnName("plan").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.BillingPeriod).HasColumnName("billing_period").HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.CurrentPeriodStart).HasColumnName("current_period_start");
            entity.Property(e => e.CurrentPeriodEnd).HasColumnName("current_period_end");
            entity.Property(e => e.ScheduledPlan).HasColumnName("scheduled_plan").HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.ScheduledBillingPeriod).HasColumnName("scheduled_billing_period")
                .HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.ScheduledByUserId).HasColumnName("scheduled_by_user_id");
            entity.Property(e => e.ScheduledAt).HasColumnName("scheduled_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.PaymentMethod).HasColumnName("payment_method").HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.ProviderSubscriptionId).HasColumnName("provider_subscription_id").HasMaxLength(60);
            entity.Property(e => e.BlockedAt).HasColumnName("blocked_at");
            entity.Property(e => e.BlockedPaymentId).HasColumnName("blocked_payment_id");
            entity.Property(e => e.FullAmountCents).HasColumnName("full_amount_cents");                         // 008
            entity.Property(e => e.CardBrand).HasColumnName("card_brand").HasMaxLength(20);                      // 008
            entity.Property(e => e.CardLast4).HasColumnName("card_last4").HasMaxLength(4).IsFixedLength();       // 008
            entity.Property(e => e.ProviderCancelPendingAt).HasColumnName("provider_cancel_pending_at");         // 008
            entity.Ignore(e => e.HasScheduledChange);
            entity.Ignore(e => e.IsBlocked);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_company_subscription").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ScheduledByUserId)
                .HasConstraintName("fk_user_company_subscription_scheduled").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Payment>().WithMany().HasForeignKey(e => e.BlockedPaymentId)
                .HasConstraintName("fk_payment_company_subscription_blocked").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasIndex(e => e.BlockedPaymentId).HasFilter("blocked_payment_id IS NOT NULL")
                .HasDatabaseName("ix_company_subscriptions_blocked_payment_id");

            entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName(COMPANY_SUBSCRIPTIONS_COMPANY_INDEX);
            entity.HasIndex(e => e.ScheduledByUserId).HasFilter("scheduled_by_user_id IS NOT NULL")
                .HasDatabaseName("ix_company_subscriptions_scheduled_by_user_id");
        });

        modelBuilder.Entity<PlanChange>(entity =>
        {
            entity.ToTable("plan_changes");
            entity.HasKey(e => e.PlanChangeId).HasName("plan_changes_pkey");
            entity.Property(e => e.PlanChangeId).HasColumnName("plan_change_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.FromPlan).HasColumnName("from_plan").HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.FromBillingPeriod).HasColumnName("from_billing_period")
                .HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.ToPlan).HasColumnName("to_plan").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.ToBillingPeriod).HasColumnName("to_billing_period")
                .HasConversion<short?>().HasColumnType("smallint");
            entity.Property(e => e.AmountCents).HasColumnName("amount_cents");
            entity.Property(e => e.PaymentResult).HasColumnName("payment_result").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.PaymentReference).HasColumnName("payment_reference").HasMaxLength(100);
            entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.EffectiveAt).HasColumnName("effective_at");
            entity.Property(e => e.PaymentId).HasColumnName("payment_id");
            entity.HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId)
                .HasConstraintName("fk_payment_plan_change").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasIndex(e => e.PaymentId).HasFilter("payment_id IS NOT NULL")
                .HasDatabaseName("ix_plan_changes_payment_id");

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_plan_change").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId)
                .HasConstraintName("fk_user_plan_change").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.CompanyId, e.CreatedAt }).IsDescending(false, true)
                .HasDatabaseName("ix_plan_changes_company_created_at");
            entity.HasIndex(e => e.ChangedByUserId).HasFilter("changed_by_user_id IS NOT NULL")
                .HasDatabaseName("ix_plan_changes_changed_by_user_id");
        });
    }

    /// <summary>005 (data-model.md): dados de cobrança, cobranças e avisos do provedor.</summary>
    private static void ConfigurePayments(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CompanyBillingProfile>(entity =>
        {
            entity.ToTable("company_billing_profiles");
            entity.HasKey(e => e.CompanyBillingProfileId).HasName("company_billing_profiles_pkey");
            entity.Property(e => e.CompanyBillingProfileId).HasColumnName("company_billing_profile_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            entity.Property(e => e.CpfCnpj).HasColumnName("cpf_cnpj").HasMaxLength(14).IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(260).IsRequired();
            entity.Property(e => e.ProviderCustomerId).HasColumnName("provider_customer_id").HasMaxLength(60);
            entity.Property(e => e.ProviderNotificationsDisabledAt).HasColumnName("provider_notifications_disabled_at");
            entity.Property(e => e.UpdatedByUserId).HasColumnName("updated_by_user_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Ignore(e => e.IsCompany);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_company_billing_profile").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId)
                .HasConstraintName("fk_user_company_billing_profile").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName(BILLING_PROFILES_COMPANY_INDEX);
            entity.HasIndex(e => e.UpdatedByUserId).HasFilter("updated_by_user_id IS NOT NULL")
                .HasDatabaseName("ix_company_billing_profiles_updated_by_user_id");
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments");
            entity.HasKey(e => e.PaymentId).HasName("payments_pkey");
            entity.Property(e => e.PaymentId).HasColumnName("payment_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.Plan).HasColumnName("plan").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.BillingPeriod).HasColumnName("billing_period").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.ListAmountCents).HasColumnName("list_amount_cents");                          // 008
            entity.Property(e => e.ProrationCreditCents).HasColumnName("proration_credit_cents").HasDefaultValue(0); // 008
            entity.Property(e => e.AmountCents).HasColumnName("amount_cents");
            entity.Property(e => e.Method).HasColumnName("method").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.Status).HasColumnName("status").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.DueDate).HasColumnName("due_date").HasColumnType("date");
            entity.Property(e => e.ProviderPaymentId).HasColumnName("provider_payment_id").HasMaxLength(60);
            entity.Property(e => e.ProviderSubscriptionId).HasColumnName("provider_subscription_id").HasMaxLength(60);
            entity.Property(e => e.CardBrand).HasColumnName("card_brand").HasMaxLength(20);                      // 008
            entity.Property(e => e.CardLast4).HasColumnName("card_last4").HasMaxLength(4).IsFixedLength();       // 008
            entity.Property(e => e.PaidWithSavedCard).HasColumnName("paid_with_saved_card").HasDefaultValue(false);   // 008
            entity.Property(e => e.SavedCardOnPayment).HasColumnName("saved_card_on_payment").HasDefaultValue(false); // 008
            entity.Property(e => e.AppliedAt).HasColumnName("applied_at");                                       // 008
            entity.Property(e => e.PeriodStart).HasColumnName("period_start");
            entity.Property(e => e.PeriodEnd).HasColumnName("period_end");
            entity.Property(e => e.FailureReason).HasColumnName("failure_reason").HasMaxLength(260);
            entity.Property(e => e.LastSyncedAt).HasColumnName("last_synced_at");
            entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(e => e.ConfirmedAt).HasColumnName("confirmed_at");
            entity.Property(e => e.CanceledAt).HasColumnName("canceled_at");
            entity.Property(e => e.RefundedAt).HasColumnName("refunded_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Ignore(e => e.IsChangeAttempt);
            entity.Ignore(e => e.IsOpen);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_payment").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId)
                .HasConstraintName("fk_user_payment").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.CompanyId, e.CreatedAt }).IsDescending(false, true)
                .HasDatabaseName("ix_payments_company_created_at");
            entity.HasIndex(e => e.ProviderPaymentId).IsUnique().HasFilter("provider_payment_id IS NOT NULL")
                .HasDatabaseName(PAYMENTS_PROVIDER_PAYMENT_INDEX);
            entity.HasIndex(e => e.ProviderSubscriptionId).HasFilter("provider_subscription_id IS NOT NULL")
                .HasDatabaseName("ix_payments_provider_subscription_id");
            entity.HasIndex(e => e.CompanyId).IsUnique().HasFilter("kind IN (1, 2) AND status = 1")
                .HasDatabaseName(PAYMENTS_COMPANY_PENDING_CHANGE_INDEX);
            entity.HasIndex(e => e.CreatedByUserId).HasFilter("created_by_user_id IS NOT NULL")
                .HasDatabaseName("ix_payments_created_by_user_id");
        });

        modelBuilder.Entity<PaymentWebhookEvent>(entity =>
        {
            entity.ToTable("payment_webhook_events");
            entity.HasKey(e => e.PaymentWebhookEventId).HasName("payment_webhook_events_pkey");
            entity.Property(e => e.PaymentWebhookEventId).HasColumnName("payment_webhook_event_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.ProviderEventId).HasColumnName("provider_event_id").HasMaxLength(80).IsRequired();
            entity.Property(e => e.Event).HasColumnName("event").HasMaxLength(60).IsRequired();
            entity.Property(e => e.ProviderPaymentId).HasColumnName("provider_payment_id").HasMaxLength(60);
            entity.Property(e => e.ReceivedAt).HasColumnName("received_at");
            entity.Property(e => e.ProcessedAt).HasColumnName("processed_at");
            entity.Property(e => e.Error).HasColumnName("error").HasMaxLength(500);
            entity.Property(e => e.Outcome).HasColumnName("outcome").HasConversion<short>().HasColumnType("smallint")
                .HasDefaultValue(PaymentWebhookOutcome.Received).HasSentinel((PaymentWebhookOutcome)0);           // 008

            entity.HasIndex(e => e.ProviderEventId).IsUnique().HasDatabaseName(WEBHOOK_EVENTS_PROVIDER_EVENT_INDEX);
        });

        // 008 (R-10): cartão salvo da empresa — só o token cifrado, a bandeira e o final.
        modelBuilder.Entity<CompanySavedCard>(entity =>
        {
            entity.ToTable("company_saved_cards");
            entity.HasKey(e => e.CompanySavedCardId).HasName("company_saved_cards_pkey");
            entity.Property(e => e.CompanySavedCardId).HasColumnName("company_saved_card_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.ProviderCustomerId).HasColumnName("provider_customer_id").HasMaxLength(60).IsRequired();
            entity.Property(e => e.TokenEncrypted).HasColumnName("token_encrypted").HasMaxLength(512).IsRequired();
            entity.Property(e => e.Brand).HasColumnName("brand").HasMaxLength(20).IsRequired();
            entity.Property(e => e.Last4).HasColumnName("last4").HasMaxLength(4).IsFixedLength().IsRequired();
            entity.Property(e => e.SavedByUserId).HasColumnName("saved_by_user_id");
            entity.Property(e => e.SourcePaymentId).HasColumnName("source_payment_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(UTC_NOW_SQL);

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_company_saved_card").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.SavedByUserId)
                .HasConstraintName("fk_user_company_saved_card").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<Payment>().WithMany().HasForeignKey(e => e.SourcePaymentId)
                .HasConstraintName("fk_payment_company_saved_card").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName(SAVED_CARDS_COMPANY_INDEX);
            entity.HasIndex(e => e.SavedByUserId).HasFilter("saved_by_user_id IS NOT NULL")
                .HasDatabaseName("ix_company_saved_cards_saved_by_user_id");
            entity.HasIndex(e => e.SourcePaymentId).HasFilter("source_payment_id IS NOT NULL")
                .HasDatabaseName("ix_company_saved_cards_source_payment_id");
        });

        // 008 (R-05): rodadas da conciliação — só contadores.
        modelBuilder.Entity<PaymentReconciliationRun>(entity =>
        {
            entity.ToTable("payment_reconciliation_runs");
            entity.HasKey(e => e.PaymentReconciliationRunId).HasName("payment_reconciliation_runs_pkey");
            entity.Property(e => e.PaymentReconciliationRunId).HasColumnName("payment_reconciliation_run_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<short>().HasColumnType("smallint");
            entity.Property(e => e.RunDate).HasColumnName("run_date").HasColumnType("date");
            entity.Property(e => e.StartedAt).HasColumnName("started_at");
            entity.Property(e => e.FinishedAt).HasColumnName("finished_at");
            entity.Property(e => e.ItemsChecked).HasColumnName("items_checked").HasDefaultValue(0);
            entity.Property(e => e.ItemsChanged).HasColumnName("items_changed").HasDefaultValue(0);
            entity.Property(e => e.ItemsFailed).HasColumnName("items_failed").HasDefaultValue(0);

            entity.HasIndex(e => e.RunDate).IsUnique().HasFilter("kind = 2")
                .HasDatabaseName(RECONCILIATION_RUNS_DAILY_DATE_INDEX);
            entity.HasIndex(e => new { e.Kind, e.StartedAt }).HasDatabaseName("ix_payment_reconciliation_runs_kind_started_at");
        });
    }

    /// <summary>007: códigos de verificação, pedidos de redefinição de senha e outbox de emails (data-model.md).</summary>
    private static void ConfigureEmails(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EmailVerification>(entity =>
        {
            entity.ToTable("email_verifications");
            entity.HasKey(e => e.EmailVerificationId).HasName("email_verifications_pkey");
            entity.Property(e => e.EmailVerificationId).HasColumnName("email_verification_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
            entity.Property(e => e.CodeHash).HasColumnName("code_hash").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.Attempts).HasColumnName("attempts").HasDefaultValue(0);
            entity.Property(e => e.ConsumedAt).HasColumnName("consumed_at");
            entity.Property(e => e.SupersededAt).HasColumnName("superseded_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Ignore(e => e.IsLocked);

            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_email_verification").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.UserId, e.CreatedAt }).IsDescending(false, true)
                .HasDatabaseName(EMAIL_VERIFICATIONS_USER_CREATED_INDEX);
        });

        modelBuilder.Entity<PasswordReset>(entity =>
        {
            entity.ToTable("password_resets");
            entity.HasKey(e => e.PasswordResetId).HasName("password_resets_pkey");
            entity.Property(e => e.PasswordResetId).HasColumnName("password_reset_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.UsedAt).HasColumnName("used_at");
            entity.Property(e => e.SupersededAt).HasColumnName("superseded_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);

            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_password_reset").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.TokenHash).IsUnique().HasDatabaseName(PASSWORD_RESETS_TOKEN_HASH_INDEX);
            entity.HasIndex(e => new { e.UserId, e.CreatedAt }).IsDescending(false, true)
                .HasDatabaseName(PASSWORD_RESETS_USER_CREATED_INDEX);
        });

        modelBuilder.Entity<EmailMessage>(entity =>
        {
            entity.ToTable("email_messages");
            entity.HasKey(e => e.EmailMessageId).HasName("email_messages_pkey");
            entity.Property(e => e.EmailMessageId).HasColumnName("email_message_id").UseIdentityByDefaultColumn();
            entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().HasColumnType("integer");
            entity.Property(e => e.ToEmail).HasColumnName("to_email").HasMaxLength(254).IsRequired();
            entity.Property(e => e.ToName).HasColumnName("to_name").HasMaxLength(120);
            entity.Property(e => e.Payload).HasColumnName("payload").HasColumnType("jsonb");
            entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().HasColumnType("integer")
                .HasDefaultValue(EmailStatus.Pending).HasSentinel((EmailStatus)0);
            entity.Property(e => e.Attempts).HasColumnName("attempts").HasDefaultValue(0);
            entity.Property(e => e.NextAttemptAt).HasColumnName("next_attempt_at");
            entity.Property(e => e.ProviderMessageId).HasColumnName("provider_message_id").HasMaxLength(100);
            entity.Property(e => e.LastError).HasColumnName("last_error").HasMaxLength(300);
            entity.Property(e => e.CompanyId).HasColumnName("company_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.DedupeKey).HasColumnName("dedupe_key").HasMaxLength(100);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql(UTC_NOW_SQL);
            entity.Property(e => e.SentAt).HasColumnName("sent_at");

            entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId)
                .HasConstraintName("fk_company_email_message").OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_email_message").OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.DedupeKey).IsUnique().HasDatabaseName(EMAIL_MESSAGES_DEDUPE_KEY_INDEX);
            entity.HasIndex(e => e.NextAttemptAt).HasFilter("status IN (1, 2)").HasDatabaseName(EMAIL_MESSAGES_PENDING_INDEX);
            entity.HasIndex(e => e.CompanyId).HasFilter("company_id IS NOT NULL").HasDatabaseName("ix_email_messages_company_id");
            entity.HasIndex(e => e.UserId).HasFilter("user_id IS NOT NULL").HasDatabaseName("ix_email_messages_user_id");
        });
    }

    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter() : base(
            v => DateTime.SpecifyKind(v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v, DateTimeKind.Unspecified),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    private sealed class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableUtcDateTimeConverter() : base(
            v => v.HasValue
                ? DateTime.SpecifyKind(v.Value.Kind == DateTimeKind.Local ? v.Value.ToUniversalTime() : v.Value, DateTimeKind.Unspecified)
                : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
        {
        }
    }
}
