// The rules every form follows, so a new one cannot skip them: see src/shared/forms.
// It also checks that every API service that is used can be injected.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseTemplate } from '@angular/compiler';

const root = fileURLToPath(new URL('..', import.meta.url));
const NOT_TEXT = ['checkbox', 'radio', 'hidden', 'button', 'submit', 'reset', 'file', 'range', 'color', 'image'];
const TYPED = ['text', 'password', 'email', 'tel', 'url', 'search'];
// Filter panels of lists: nothing in them is saved, so there is nothing to validate
const LIST_FILTERS = [
    'src/app/roles/roles.component.html',
    'src/app/users/users.component.html',
    'src/app/tenants/tenants.component.html',
    'src/shared/components/table-filter/table-filter.component.html',
];
const IMPORTS = /\bimports\s*:\s*\[[^\]]*\bFORM_IMPORTS\b/;

/** Elements under a node, also inside control flow blocks and templates. */
function* elements(node) {
    if (node.name && node.attributes) {
        yield node;
    }
    for (const key of ['children', 'branches', 'cases', 'groups']) {
        for (const child of node[key] ?? []) {
            yield* elements(child);
        }
    }
    for (const key of ['empty', 'placeholder', 'loading', 'error']) {
        if (node[key]?.children) {
            yield* elements(node[key]);
        }
    }
}

const attribute = (element, name) => (element.attributes ?? []).find((a) => a.name === name)?.value;
const binding = (element, name) => (element.inputs ?? []).find((i) => i.name === name)?.value.source;
const has = (element, name) => attribute(element, name) !== undefined || binding(element, name) !== undefined;
const hasClass = (element, name) =>
    (attribute(element, 'class') ?? '').split(/\s+/).includes(name) || binding(element, name) !== undefined;

function isTextField(element) {
    return (
        element.name === 'textarea' ||
        element.name === 'select' ||
        (element.name === 'input' && !NOT_TEXT.includes(attribute(element, 'type')))
    );
}

// <ng-content> has neither outputs nor references
const listens = (element, name) => (element.outputs ?? []).some((o) => o.name === name);
const isBound = (element) => ['ngModel', 'formControlName', 'formControl'].some((name) => has(element, name));

function checkForm(form, report) {
    const all = [...elements(form)].slice(1);
    const parents = new Map();
    for (const element of [form, ...all]) {
        for (const child of elements(element)) {
            if (child !== element) {
                // Elements come outermost first, so the nearest parent is written last
                parents.set(child, element);
            }
        }
    }
    const groupOf = (element) => {
        let parent = parents.get(element);
        while (parent && !hasClass(parent, 'form-group')) {
            parent = parents.get(parent);
        }
        return parent;
    };

    const isSubmit = (e) =>
        e.name === 'abp-modal-footer' ||
        (e.name === 'button' && (attribute(e, 'type') ?? 'submit') === 'submit') ||
        (e.name === 'input' && attribute(e, 'type') === 'submit');
    const fields = all.filter((e) => isTextField(e) || (has(e, 'required') && isBound(e)));

    if (!listens(form, 'validSubmit')) {
        report(form, 'the form needs (validSubmit)');
    }
    if (listens(form, 'ngSubmit')) {
        report(form, 'use (validSubmit) instead of (ngSubmit)');
    }

    for (const button of all.filter(isSubmit)) {
        const disabled = binding(button, button.name === 'abp-modal-footer' ? 'saveDisabled' : 'disabled');
        if (/valid/i.test(disabled ?? '')) {
            report(button, 'Save stays clickable on an invalid form: disable it only while saving or loading');
        }
    }

    for (const field of fields) {
        // Only a fixed readonly: a bound one can be typed into
        if (attribute(field, 'readonly') !== undefined) {
            continue;
        }
        const name = attribute(field, 'name') ?? attribute(field, 'formControlName') ?? attribute(field, 'id') ?? '';
        const label = `${field.name} "${name}"`;
        const group = groupOf(field);
        // One summary serves all the radios of a name
        const radios =
            group && attribute(field, 'type') === 'radio'
                ? [...elements(group)].filter((e) => attribute(e, 'name') === attribute(field, 'name'))
                : [field];
        const references = radios.flatMap((e) => (e.references ?? []).map((r) => r.name));
        const summary =
            group &&
            [...elements(group)].some(
                (e) => e.name === 'abp-validation-summary' && references.includes(binding(e, 'controlEl'))
            );

        if (!summary) {
            report(field, `${label} needs an abp-validation-summary with its [controlEl] in the same .form-group`);
        }
        if (has(field, 'maxlength')) {
            report(field, `${label}: maxlength cuts text silently, use maxChars`);
        }
        const typed =
            field.name === 'textarea' || (field.name === 'input' && TYPED.includes(attribute(field, 'type') ?? 'text'));
        if (typed && !has(field, 'maxChars')) {
            report(field, `${label} needs maxChars`);
        }
        if (has(field, 'required') && !(group && hasClass(group, 'required'))) {
            report(field, `${label} is required: add the class "required" to its .form-group`);
        }
    }
}

/** What is wrong with one template. `component` is the source of its .ts file. */
function checkTemplate(source, file, component) {
    if (LIST_FILTERS.includes(file)) {
        return [];
    }
    const { nodes, errors } = parseTemplate(source, file);
    if (errors?.length) {
        return errors.map((e) => `${file}: ${e}`);
    }

    const problems = [];
    const report = (element, message) => problems.push(`${file}:${element.sourceSpan.start.line + 1} ${message}`);
    const all = [...elements({ children: nodes })];
    const forms = all.filter((e) => e.name === 'form');
    const inForms = new Set(forms.flatMap((form) => [...elements(form)]));

    // Covers a [formGroup] on a div and fields moved into a child component
    for (const element of all.filter((e) => isBound(e) && !inForms.has(e))) {
        report(element, `${element.name} is bound outside a <form>: keep a form and its fields in one template`);
    }
    forms.forEach((form) => checkForm(form, report));

    // Without the import, (validSubmit) silently does nothing
    if (forms.some((form) => listens(form, 'validSubmit')) && !IMPORTS.test(component)) {
        problems.push(`${file}: its component must import FORM_IMPORTS`);
    }
    return problems;
}

/** The checker checks itself first, so that it cannot silently stop finding things. */
function selfTest() {
    const component = 'imports: [...FORM_IMPORTS]';
    const field = (attributes, groupClass = 'form-group required') =>
        `<div class="${groupClass}"><input name="a" [(ngModel)]="a" ${attributes} #el />` +
        '<abp-validation-summary [controlEl]="el"></abp-validation-summary></div>';
    const form = (content) => `<form (validSubmit)="save()">${content}</form>`;

    const good = form(
        `@if (x) { ${field('required maxChars="3"')} }<input readonly [value]="b" />` +
            '<ng-content><span>fallback</span></ng-content><button type="submit" [disabled]="saving">Save</button>'
    );
    const bad = [
        ['needs (validSubmit)', `<form (ngSubmit)="save()">${field('maxChars="3"')}</form>`],
        [
            'needs (validSubmit)',
            '<form><input type="radio" [(ngModel)]="a" /><button type="button" (click)="save()"></button></form>',
        ],
        [
            'outside a <form>',
            '<div [formGroup]="group"><input formControlName="a" /><button (click)="save()"></button></div>',
        ],
        ['outside a <form>', field('maxChars="3"')],
        ['needs an abp-validation-summary', form('<input type="checkbox" [(ngModel)]="a" required />')],
        ['needs an abp-validation-summary', form('<select [(ngModel)]="a" required></select>')],
        ['needs an abp-validation-summary', form('<p-select formControlName="a" [required]="true"></p-select>')],
        ['needs maxChars', form(field('[readonly]="locked"'))],
        ['cuts text silently', form(field('maxlength="3"'))],
        ['class "required"', form(field('required maxChars="3"', 'form-group'))],
        ['stays clickable', form('<button [disabled]="!f.valid">Save</button>')],
    ];

    const failures = checkTemplate(good, 'good sample', component).map((p) => `rejected: ${p}`);
    for (const [expected, source] of bad) {
        if (!checkTemplate(source, 'bad sample', component).some((p) => p.includes(expected))) {
            failures.push(`accepted, though "${expected}" was expected: ${source}`);
        }
    }
    if (!checkTemplate(good, 'good sample', '').some((p) => p.includes('FORM_IMPORTS'))) {
        failures.push('a missing FORM_IMPORTS was accepted');
    }
    if (failures.length) {
        console.error(['The form check itself is broken.', ...failures].join('\n'));
        process.exit(1);
    }
}

selfTest();

const problems = [];
// Without this, the build passes and the page that needs the service stays empty
const PROXIES = 'src/shared/service-proxies/service-proxy.module.ts';
const provided = new Set(readFileSync(join(root, PROXIES), 'utf8').match(/\w+ServiceProxy\b/g));
for (const entry of readdirSync(join(root, 'src'), { recursive: true, withFileTypes: true })) {
    if (!entry.isFile() || !/\.(html|ts)$/.test(entry.name) || entry.name === 'index.html') {
        continue;
    }
    const path = join(entry.parentPath, entry.name);
    const file = relative(root, path).replaceAll('\\', '/');
    const source = readFileSync(path, 'utf8');

    if (entry.name.endsWith('.ts')) {
        if (!file.startsWith('src/shared/service-proxies/')) {
            for (const name of new Set(source.match(/\b[A-Z]\w*ServiceProxy\b/g))) {
                if (!provided.has(name)) {
                    problems.push(`${file}: add ${name} to ${PROXIES}`);
                }
            }
        }
        const inline = source.match(/\btemplate\s*:\s*(`[^`]*`|'.*'|".*")/)?.[1];
        if (inline && /<form\b|ngModel|formControl/.test(inline)) {
            problems.push(`${file}: a form needs its own .html file, so that it can be checked`);
        }
        continue;
    }

    const component = path.replace(/html$/, 'ts');
    problems.push(...checkTemplate(source, file, existsSync(component) ? readFileSync(component, 'utf8') : ''));
}

if (problems.length) {
    console.error(problems.join('\n'));
    process.exit(1);
}
console.log('Forms follow the rules.');
