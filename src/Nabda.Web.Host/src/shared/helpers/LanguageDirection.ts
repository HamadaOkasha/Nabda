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
