/** Komunikat dla użytkownika z odpowiedzi błędu API (ProblemDetails / ValidationProblem). */
export type Problem = { message: string; fields: Record<string, string> }

const englishDefaults = new Set(['Bad Request', 'Not Found', 'Conflict', 'One or more validation errors occurred.'])

export function problem(status: number, data: unknown): Problem {
  const d = (data ?? {}) as { title?: string; errors?: Record<string, string[]> }
  const fields: Record<string, string> = {}
  for (const [k, v] of Object.entries(d.errors ?? {})) fields[k.charAt(0).toLowerCase() + k.slice(1)] = v[0]
  const title = d.title
  const message =
    Object.keys(fields).length > 0 ? 'Popraw zaznaczone pola.'
    : status < 500 && title && !englishDefaults.has(title) ? title
    : status === 404 ? 'Nie znaleziono – mogło zostać usunięte.'
    : status < 500 ? 'Błędne dane.'
    : 'Błąd serwera. Spróbuj ponownie za chwilę.'
  return { message, fields }
}

/** Jedno zdanie: komunikat + pierwsze błędy pól (do paska „nie udało się wysłać”). */
export const problemText = (p: Problem) =>
  Object.keys(p.fields).length ? Object.values(p.fields).join(' ') : p.message
