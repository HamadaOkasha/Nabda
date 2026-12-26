import { NabdaTemplatePage } from './app.po';

describe('Nabda App', function () {
    let page: NabdaTemplatePage;

    beforeEach(() => {
        page = new NabdaTemplatePage();
    });

    it('should display message saying app works', () => {
        page.navigateTo();
        expect(page.getParagraphText()).toEqual('app works!');
    });
});
