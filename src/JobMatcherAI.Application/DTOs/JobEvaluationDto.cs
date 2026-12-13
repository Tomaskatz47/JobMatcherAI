using System.ComponentModel;

namespace JobMatcherAI.Application.DTOs;

[Description("Resultado estructurado de la evaluación técnica y funcional de compatibilidad (fit) entre el perfil de un candidato y una oferta laboral específica.")]
public sealed record JobEvaluationDto
{
    [Description("Puntaje entero entre 0 y 100 que cuantifica la compatibilidad real del candidato con la vacante (0-39: bajo ajuste o brechas excluyentes; 40-69: ajuste parcial; 70-84: buen ajuste técnico y de seniority; 85-100: ajuste sobresaliente en rol, stack, experiencia y dominio).")]
    public int FitScore { get; init; }

    [Description("Lista de habilidades técnicas, herramientas, idiomas o experiencias de dominio requeridas o valoradas en la oferta que coinciden con evidencia explícita en el perfil del candidato (usar nombres canónicos).")]
    public List<string> MatchedSkills { get; init; } = [];

    [Description("Lista de requisitos técnicos, años de experiencia, seniority, idiomas o conocimientos de dominio solicitados por la vacante que están ausentes o son insuficientes en el perfil actual del candidato.")]
    public List<string> MissingGaps { get; init; } = [];

    [Description("Justificación objetiva, clara y concisa en español (2 a 4 oraciones) que explica el porqué del FitScore asignado, ponderando fortalezas clave frente a las brechas detectadas respecto del puesto.")]
    public string FitRationale { get; init; } = string.Empty;

    [Description("Recomendación accionable y específica en español para adaptar o destacar secciones, logros y palabras clave existentes del CV del candidato de cara a esta oferta concreta, sin sugerir inventar experiencia falsa.")]
    public string CvTailoringTip { get; init; } = string.Empty;
}
