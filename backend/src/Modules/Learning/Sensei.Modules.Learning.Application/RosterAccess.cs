namespace Sensei.Modules.Learning.Application;

public static class RosterAccess
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("roster-access", 2, "roster-access-1", "security-identity-policies",
            L("Кто видит график дежурств?", "Who may view the shift roster?"), L("Собери политику доступа для нескольких филиалов, не блокируя заменяющих сотрудников.", "Make a branch-specific access policy that supports temporary coverage."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("Активный сотрудник, нужный филиал, без роли, есть подтверждённая замена на сегодня. Доступ сегодня?", "Active at this branch, no role, confirmed cover today. May they read today?"), [new("o0", L("Нет", "No")), new("o1", L("Да", "Yes")), new("o2", L("Только после смены", "After the shift only"))], "o1",
                L("Проверь отдельно обязательные условия и альтернативные основания.", "Separate mandatory conditions from alternatives."), L("Да", "Yes")),
             new("roster-access-v1", "roster-access-policy", "transfer", L("Кто видит график дежурств?", "Who may view the shift roster?"),
                L("Учебная матрица без реальных учётных записей. Расписание филиала видно только действующему сотруднику этого филиала с ролью координатора или с временным назначением на эту дату. Отсутствие подтверждения филиала или занятости означает отказ. Если роль не указана, временного назначения достаточно.", "Synthetic roster. Only active staff of the same branch may read its schedule, and only if they are coordinators or have cover duty on the requested date. Unknown employment or branch means deny. A valid cover assignment suffices even without a role."), [], "roster-access-v1", L("Проверь отдельно обязательные условия и альтернативные основания.", "Separate mandatory conditions from alternatives."), L("Обеим веткам нужны подтверждение трудоустройства и совпадение филиала. Роль и замена на указанную дату взаимозаменяемы.", "Require active staff and a matching branch in both cases. Coordinator and dated cover are alternative grants."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 4 ||
            p[0] is not ("active" or "known" or "unless") ||
            p[1] is not ("known" or "same" or "maybe") ||
            p[2] is not ("role" or "or" or "both" or "fallback") ||
            p[3] is not ("any" or "today"))
            throw new ArgumentException("invalid_plan");
        Trial Check(string employment,string branch,bool coordinator,string cover,bool expected)
        {
            bool active = p[0] switch {"active"=>employment=="active","known"=>employment!="?",_=>employment!="inactive"};
            bool local = p[1] switch {"known"=>branch!="?","same"=>branch=="A",_=>branch!="B"};
            bool assigned = cover=="today" || cover=="expired" && p[3]=="any";
            bool grant = p[2] switch {"role"=>coordinator,"or"=>coordinator||assigned,"both"=>coordinator&&assigned,_=>coordinator?true:assigned};
            bool actual = active && local && grant;
            string Verdict(bool ok) => ok ? "ALLOW" : "DENY";
            return new($"{employment} · {branch}→A · {(coordinator?"lead":"staff")} · {cover}",
                [$"staff={active} · branch={local} · grant={grant}",$"{Verdict(actual)} / {Verdict(expected)}"],actual==expected);
        }
        Trial[] sample=[Check("active","A",true,"none",true),Check("active","A",false,"today",true),Check("active","B",true,"none",false)];
        return assess ? [..sample,Check("inactive","A",true,"today",false),Check("?","A",true,"none",false),Check("active","?",false,"today",false),Check("active","A",false,"expired",false),Check("active","B",false,"today",false)] : sample;
    }
}
