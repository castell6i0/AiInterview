'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../../src/AiInterview.Web/wwwroot/js/practice.js'), 'utf8');
function harness({ value = '', result = false, form = true } = {}) {
    const events = {}, nodes = {};
    const node = extra => ({ events: {}, attributes: {}, focused: 0, textContent: '', addEventListener(name, fn, capture) { this.events[name] = { fn, capture }; },
        setAttribute(name, text) { this.attributes[name] = text; }, removeAttribute(name) { delete this.attributes[name]; }, focus() { this.focused++; }, ...extra });
    if (result) nodes.result = node();
    if (form) Object.assign(nodes, { practiceForm: node({ noValidate: false }), practiceAnswer: node({ value, maxLength: 20000 }), practiceCount: node(), practiceError: node() });
    vm.runInNewContext(source, { document: { getElementById: id => nodes[id] || null }, window: { addEventListener(name, fn) { events[name] = fn; } } });
    const fire = fn => { const event = { prevented: false, preventDefault() { this.prevented = true; } }; fn(event); return event.prevented; };
    return { nodes, type(text) { nodes.practiceAnswer.value = text; nodes.practiceAnswer.events.input.fn(); },
        submit: () => fire(nodes.practiceForm.events.submit.fn), fail: () => nodes.practiceForm.events.requestfailed.fn(), leaving: () => fire(events.beforeunload) };
}

test('result page moves focus to the result and needs no form', () => {
    const h = harness({ result: true, form: false });
    assert.equal(h.nodes.result.focused, 1);
});

test('counter shows used characters, then the remaining ones near the limit', () => {
    const h = harness({ value: 'abc' });
    assert.equal(h.nodes.practiceCount.textContent, '3 / 20.000 ký tự');
    h.type('a'.repeat(19520));
    assert.equal(h.nodes.practiceCount.textContent, 'Còn 480 ký tự');
});

test('blank answer is stopped before any request, with an error on the field', () => {
    const h = harness();
    assert.equal(h.nodes.practiceForm.noValidate, true);
    assert.equal(h.nodes.practiceForm.events.submit.capture, true, 'must run before the AJAX submit handler');
    h.type(' \n\t ');
    assert.equal(h.submit(), true);
    assert.equal(h.nodes.practiceError.textContent, 'Nhập câu trả lời trước khi nộp.');
    assert.equal(h.nodes.practiceAnswer.attributes['aria-invalid'], 'true');
    assert.equal(h.nodes.practiceAnswer.focused, 1);
    h.type('Câu trả lời');
    assert.equal(h.nodes.practiceError.textContent, '');
    assert.equal(h.nodes.practiceAnswer.attributes['aria-invalid'], undefined);
    h.type('a'.repeat(20001));
    assert.equal(h.submit(), true);
    h.type('a'.repeat(20000));
    assert.equal(h.submit(), false);
});

test('leaving warns only while typed text has not been submitted', () => {
    const h = harness({ value: 'Bài nháp' });
    assert.equal(h.leaving(), false);
    h.type('Bài sửa');
    assert.equal(h.leaving(), true);
    assert.equal(h.submit(), false);
    assert.equal(h.leaving(), false, 'redirect after submit must not prompt');
    h.fail();
    assert.equal(h.leaving(), true, 'a rejected submit leaves unsaved text');
});
