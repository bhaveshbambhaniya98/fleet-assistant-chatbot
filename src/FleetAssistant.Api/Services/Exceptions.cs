namespace FleetAssistant.Api.Services;

/// <summary>Maps to 404. Also used when a resource exists but belongs to someone else.</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>Maps to 503 with a fixed, user-safe message.</summary>
public class AiUnavailableException(Exception? inner = null)
    : Exception("The AI service is not responding. Please try again.", inner);

/// <summary>Maps to 401.</summary>
public class AuthenticationFailedException(string message) : Exception(message);

/// <summary>Maps to 409: the request conflicts with the current state (e.g. reviewing a report twice).</summary>
public class ConflictException(string message) : Exception(message);
