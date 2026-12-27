export interface ServerValidationError {
    message: string;
    members?: string[];
}

export interface ServerErrorTarget {
    /** Puts each error under its field and returns the ones that have none. */
    showServerErrors(errors: ServerValidationError[]): ServerValidationError[];
}

/** The form that was submitted last and is still on screen. */
export const serverErrors: { active: ServerErrorTarget | null } = { active: null };
