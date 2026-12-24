export const API_URL = (process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5080").replace(/\/$/, "");

/** An error the API explained, with a message that can be shown as is. */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly code: string,
    message: string,
    public readonly fieldErrors: Record<string, string[]> = {},
  ) {
    super(message);
    this.name = "ApiError";
  }
}

type Problem = { title?: string; type?: string; status?: number; errors?: Record<string, string[]> };

/** Turns an ASP.NET Core ProblemDetails body (or anything else) into an ApiError. */
export function toApiError(status: number, body: unknown): ApiError {
  const problem = (body && typeof body === "object" ? body : {}) as Problem;
  if (status === 429) {
    return new ApiError(status, "rate_limited", "Too many attempts. Please wait a few minutes and try again.");
  }
  if (status === 401 && !problem.title) {
    return new ApiError(status, "unauthorized", "Please sign in again.");
  }
  const message = problem.title || (status >= 500 ? "Something went wrong on our side. Please try again." : "Request failed.");
  return new ApiError(status, problem.type || `http_${status}`, message, normaliseFieldErrors(problem.errors));
}

/** "Customer.Email" -> "email", so form fields can find their own errors. */
export function normaliseFieldErrors(errors: Record<string, string[]> | undefined): Record<string, string[]> {
  if (!errors) return {};
  return Object.fromEntries(
    Object.entries(errors).map(([key, value]) => {
      const last = key.split(".").pop() ?? key;
      return [last.charAt(0).toLowerCase() + last.slice(1), value];
    }),
  );
}

export async function api<T>(path: string, init: RequestInit & { token?: string | null } = {}): Promise<T> {
  const { token, headers, ...rest } = init;
  let response: Response;
  try {
    response = await fetch(`${API_URL}${path}`, {
      ...rest,
      headers: {
        Accept: "application/json",
        ...(rest.body ? { "Content-Type": "application/json" } : {}),
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...headers,
      },
    });
  } catch {
    throw new ApiError(0, "network", "Can't reach the booking server. Check your connection and try again.");
  }

  if (response.status === 204) return undefined as T;

  const text = await response.text();
  const body = text ? safeJson(text) : null;
  if (!response.ok) throw toApiError(response.status, body);
  return body as T;
}

function safeJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
}
