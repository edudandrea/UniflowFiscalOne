namespace back.TaxCore;

public static class ReformCalendar
{
    public const string Law = "https://www2.camara.leg.br/legin/fed/leicom/2025/leicomplementar-214-16-janeiro-2025-796905-normaatualizada-pl.html";
    public const string CalendarSource = "https://www.gov.br/receitafederal/pt-br/acesso-a-informacao/acoes-e-programas/reforma-tributaria-do-consumo/entenda";

    public static TransitionYear For(int year) => year switch
    {
        < 2026 => new(year, 1, 0, "Modelo anterior à transição"),
        2026 => new(year, 1, 0, "CBS 0,9% e IBS estadual 0,1%, com dispensa condicionada"),
        2027 or 2028 => new(year, 1, 0, "IBS estadual e municipal de 0,05% cada. CBS com redução de 0,1 ponto percentual no regime padrão."),
        >= 2029 and <= 2032 => new(year, 1 - (year - 2028) / 10m, (year - 2028) / 10m, "Transição de ICMS e ISS para IBS"),
        _ => new(year, 0, 1, "Vigência integral de IBS e CBS")
    };
}
