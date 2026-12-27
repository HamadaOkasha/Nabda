"""Shows what failed in the test results (*.trx) as annotations, which can be read without opening the log."""
import pathlib
import xml.etree.ElementTree as xml

NS = '{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}'


def report(title, message):
    text = message.strip()[:1500].replace('%', '%25').replace('\r', '').replace('\n', '%0A')
    print(f'::error title={title}::{text}')


for path in sorted(pathlib.Path('.').rglob('*.trx')):
    root = xml.parse(path).getroot()
    for result in root.iter(NS + 'UnitTestResult'):
        if result.get('outcome') == 'Failed':
            report('Failed test', f"{result.get('testName')}\n{result.findtext(f'.//{NS}Message') or ''}")
    # A crash, or a failure while cleaning up after the tests: no test is marked as failed
    for info in root.iter(NS + 'RunInfo'):
        if info.get('outcome') in ('Error', 'Failed'):
            report('Failed test run', f"{path.stem}\n{info.findtext(NS + 'Text') or ''}")
