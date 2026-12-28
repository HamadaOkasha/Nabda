// Before the first paint. Arabic unless English was chosen. Keep in step with LanguageDirection.ts
if (/(^|; )Abp\.Localization\.CultureName=en(;|$)/.test(document.cookie)) {
    document.documentElement.lang = 'en';
    document.documentElement.dir = 'ltr';
    document.getElementById('app-theme').setAttribute('href', 'assets/css/adminlte.min.css');
}
