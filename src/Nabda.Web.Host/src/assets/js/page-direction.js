// Before the first paint. Arabic unless English was chosen. Keep in step with LanguageDirection.ts

// Links of the public site say which language they were read in (PublicSiteAddress.cs)
(function () {
    const query = new URLSearchParams(location.search);
    const language = query.get('lang');
    if (language !== 'ar' && language !== 'en') {
        return;
    }

    document.cookie = `Abp.Localization.CultureName=${language}; path=/; max-age=${5 * 365 * 86400}`;
    if (language === 'en') {
        // The site starts in Arabic, so English was chosen there: chooseBeforeSignIn() saves it for the user
        sessionStorage.setItem('nabda.chosenLanguage', language);
    } else {
        sessionStorage.removeItem('nabda.chosenLanguage');
    }

    // Or a reload would undo what is chosen here later
    query.delete('lang');
    const rest = query.toString();
    history.replaceState(history.state, '', location.pathname + (rest ? `?${rest}` : '') + location.hash);
})();

if (/(^|; )Abp\.Localization\.CultureName=en(;|$)/.test(document.cookie)) {
    document.documentElement.lang = 'en';
    document.documentElement.dir = 'ltr';
    document.getElementById('app-theme').setAttribute('href', 'assets/css/adminlte.min.css');
}
