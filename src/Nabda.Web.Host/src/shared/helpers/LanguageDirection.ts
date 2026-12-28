/** Sets lang and dir on <html> and loads the matching AdminLTE style sheet. index.html does the same before the first paint. */
export function applyLanguageDirection(language: string): void {
    const isRtl = language === 'ar';
    document.documentElement.lang = language;
    document.documentElement.dir = isRtl ? 'rtl' : 'ltr';

    const theme = document.getElementById('app-theme');
    const href = isRtl ? 'assets/css/adminlte.rtl.min.css' : 'assets/css/adminlte.min.css';
    if (theme && theme.getAttribute('href') !== href) {
        theme.setAttribute('href', href);
    }
}

export function rememberLanguage(language: string): void {
    abp.utils.setCookieValue(
        'Abp.Localization.CultureName',
        language,
        new Date(new Date().getTime() + 5 * 365 * 86400000), // 5 years
        abp.appPath
    );
}

const CHOSEN_BEFORE_SIGN_IN = 'nabda.chosenLanguage';

/** Keeps a choice made on the sign-in pages of this tab, to save it for the user who signs in there. */
export function chooseBeforeSignIn(language: string): void {
    rememberLanguage(language);
    sessionStorage.setItem(CHOSEN_BEFORE_SIGN_IN, language);
}

/** The choice that is still to be saved, if any. */
export function choiceBeforeSignIn(): string | null {
    return sessionStorage.getItem(CHOSEN_BEFORE_SIGN_IN);
}

/** Once it is saved, or the user has chosen again. */
export function forgetChoiceBeforeSignIn(): void {
    sessionStorage.removeItem(CHOSEN_BEFORE_SIGN_IN);
}
