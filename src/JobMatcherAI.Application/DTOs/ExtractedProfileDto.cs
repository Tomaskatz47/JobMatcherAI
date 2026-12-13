using System.ComponentModel;

namespace JobMatcherAI.Application.DTOs;

[Description("Perfil profesional estructurado extraído exclusivamente de la información explícita de un currículum vitae (CV), incluyendo consultas optimizadas para portales de empleo y un resumen semántico para búsqueda vectorial.")]
public sealed record ExtractedProfileDto
{
    [Description("Nombre y apellido completo del candidato tal como aparece explícitamente en el CV. Devuelve null si no se menciona de forma clara.")]
    public string? FullName { get; init; }

    [Description("Lista de roles o títulos profesionales principales que definen el perfil del candidato según su experiencia comprobable (ej. 'Backend .NET Developer', 'Analista Funcional', 'Data Engineer'). Devuelve un arreglo vacío [] si no es identificable.")]
    public List<string> PrimaryRoles { get; init; } = [];

    [Description("Nivel de seniority estimado en función de los años de experiencia comprobables, autonomía y responsabilidades descritas en el CV (valores esperados: 'Trainee', 'Junior', 'Semi-Senior', 'Senior', 'Tech Lead', 'Architect', 'Manager' o 'Unspecified' si no hay evidencia suficiente).")]
    public string Seniority { get; init; } = string.Empty;

    [Description("Cantidad total de años de experiencia laboral relevante calculada sumando los períodos comprobables del CV (permite decimales, ej. 3.5). Devuelve null si el CV no contiene fechas laborales claras.")]
    public double? TotalYearsExperience { get; init; }

    [Description("Lista de habilidades técnicas, lenguajes, frameworks, bases de datos, herramientas y metodologías explícitas en el CV, normalizadas a su nombre canónico estándar en la industria (ej. 'C#', 'ASP.NET Core', 'PostgreSQL', 'Docker', 'REST API'). No inventar tecnologías no mencionadas.")]
    public List<string> HardSkills { get; init; } = [];

    [Description("Sectores de industria o dominios de negocio en los que el candidato demuestra experiencia explícita en el CV (ej. 'Fintech', 'E-commerce', 'Salud', 'Banca', 'Logística', 'SaaS B2B'). Devuelve un arreglo vacío [] si no se especifican.")]
    public List<string> DomainExperience { get; init; } = [];

    [Description("Ubicación geográfica actual del candidato (ciudad, provincia/estado y/o país, ej. 'Buenos Aires, Argentina') según figure en el CV. Devuelve null si no está indicada.")]
    public string? Location { get; init; }

    [Description("Idiomas mencionados explícitamente en el CV junto con su nivel si está disponible (ej. 'Español (Nativo)', 'Inglés (B2 / Intermedio-Alto)'). Devuelve un arreglo vacío [] si no se indican idiomas.")]
    public List<string> Languages { get; init; } = [];

    [Description("Entre 5 y 8 consultas cortas de búsqueda (máximo 3 a 4 palabras cada una, sin operadores booleanos complejos) optimizadas para portales de empleo como LinkedIn, Bumeran, GetOnBoard e Indeed, combinando roles principales y tecnologías clave en español e inglés.")]
    public List<string> SearchQueries { get; init; } = [];

    [Description("Resumen semántico denso en palabras clave (entre 80 y 120 palabras), redactado en tercera persona en español, que sintetiza rol, seniority, años de experiencia, stack tecnológico, dominios de negocio y logros verificables del candidato para generación de embeddings vectoriales.")]
    public string SemanticSummary { get; init; } = string.Empty;
}
