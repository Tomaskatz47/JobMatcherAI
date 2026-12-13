using JobMatcherAI.Application.DTOs;

namespace JobMatcherAI.Application.Common.Interfaces;

public interface ICvProfileExtractor
{
    Task<ExtractedProfileDto> ExtractAsync(string rawCvText, CancellationToken ct = default);
}
