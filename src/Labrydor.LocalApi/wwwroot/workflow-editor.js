(() => {
    'use strict';
    const boot = JSON.parse(document.getElementById('workflow-bootstrap').textContent);
    let draft = boot.document, stage = 0, token = null, dirty = false, busy = false, testSummary = 'No real test has been run for this draft.';
    const $ = id => document.getElementById(id);
    const all = selector => [...document.querySelectorAll(selector)];
    const node = (tag, text, className) => { const el = document.createElement(tag); if (text !== undefined) el.textContent = text; if (className) el.className = className; return el; };
    const uuid = () => { const b = crypto.getRandomValues(new Uint8Array(16)); b[6] = (b[6] & 15) | 64; b[8] = (b[8] & 63) | 128; const s = [...b].map(n => n.toString(16).padStart(2, '0')).join(''); return `${s.slice(0,8)}-${s.slice(8,12)}-${s.slice(12,16)}-${s.slice(16,20)}-${s.slice(20)}`; };
    const schemaFor = step => boot.schemas.find(s => s.kind === step.kind);
    function changed() {
        dirty = true; token = null; testSummary = 'No real test has been run for this draft.';
        $('draft-status').textContent = 'Unsaved changes'; $('validation-result').hidden = true; $('test-results').hidden = true;
        $('confirm-activation').checked = false; $('confirm-test').checked = false; updateButtons();
    }
    function updateButtons() {
        $('builder-fields').disabled = busy || !boot.canManage;
        $('run-test').disabled = busy || !token || !$('confirm-test').checked;
        $('activate-draft').disabled = busy || !token || !$('confirm-activation').checked;
        $('save-draft').disabled = busy || !boot.canManage;
        all('[data-go]').forEach(b => b.disabled = busy || (Number(b.dataset.go) === 3 && !token));
        $('next-stage').disabled = busy; $('previous-stage').disabled = busy;
    }
    function showStage(value, focus = true) {
        if (value === 3 && !token) return;
        stage = value;
        all('[data-stage]').forEach(p => p.hidden = Number(p.dataset.stage) !== stage);
        all('[data-go]').forEach(b => { if (Number(b.dataset.go) === stage) b.setAttribute('aria-current', 'step'); else b.removeAttribute('aria-current'); });
        $('previous-stage').hidden = stage === 0; $('next-stage').hidden = stage === 3;
        $('next-stage').textContent = ['Continue to actions →', 'Continue to checks →', 'Continue to review →'][stage] || '';
        $('step-position').textContent = `Step ${stage + 1} of 4`;
        if (focus) document.querySelector(`[data-stage="${stage}"] h2`).focus();
    }
    function triggerDetails() {
        ['new', 'existing', 'keep'].forEach(mode => $(`trigger-${mode}`).hidden = draft.triggerMode !== mode);
        const watch = boot.watches.find(w => w.id === draft.watchId);
        $('watch-details').textContent = watch ? `${watch.rootPath} · ${watch.events.join(', ')} · ${watch.filterCount} filters. ${watch.workflowName ? `Currently runs “${watch.workflowName}”. Activation will replace that watch's workflow link.` : 'No workflow attached.'} Existing watch settings and filters are preserved.` : 'Choose a watch to attach this sequence.';
        $('trigger-keep').textContent = boot.attached.length ? `This sequence will be updated for: ${boot.attached.join(', ')}. Their trigger settings stay the same.` : 'No existing watches are attached. You can build a reusable workflow now and attach a watch later.';
    }
    function field(labelText, input, key) {
        const label = node('label', labelText); input.dataset.key = key; label.append(input); return label;
    }
    function button(text, action, title) {
        const b = node('button', text); b.type = 'button'; if (title) b.setAttribute('aria-label', title); b.addEventListener('click', action); return b;
    }
    function riskFor(step, schema) {
        return schema.requiresDestructiveConfirmation || schema.parameters.some(f => f.isRisky && (String(step.parameters[f.name]).toLowerCase() === 'true' || (f.name === 'overwrite' && step.parameters[f.name] && step.parameters[f.name].toLowerCase() !== 'fail')));
    }
    function renderActions() {
        const container = $('action-cards'); container.replaceChildren();
        if (!draft.steps.length) container.append(node('div', 'Add your first action above. Start with a structured log to try the flow without changing files.', 'empty-actions'));
        draft.steps.forEach((step, index) => {
            const schema = schemaFor(step); if (!schema) return;
            const card = node('article', undefined, 'action-card');
            const heading = node('div', undefined, 'action-card-heading');
            heading.append(node('h3', `${index + 1}. ${schema.displayName}`));
            const controls = node('div', undefined, 'row');
            const move = offset => { const target = index + offset; [draft.steps[index], draft.steps[target]] = [draft.steps[target], draft.steps[index]]; changed(); renderActions(); };
            const up = button('↑', () => move(-1), `Move action ${index + 1} up`); up.disabled = index === 0;
            const down = button('↓', () => move(1), `Move action ${index + 1} down`); down.disabled = index === draft.steps.length - 1;
            controls.append(up, down, button('Duplicate', () => { const copy = JSON.parse(JSON.stringify(step)); copy.id = uuid(); copy.riskConfirmed = false; draft.steps.splice(index + 1, 0, copy); changed(); renderActions(); }), button('Remove', () => { draft.steps.splice(index, 1); changed(); renderActions(); }));
            heading.append(controls); card.append(heading, node('p', schema.description, 'muted'));
            const name = node('input'); name.value = step.name; name.addEventListener('input', () => { step.name = name.value; changed(); }); card.append(field('Action name', name, `steps.${index}.name`));
            const fields = node('div', undefined, 'grid action-fields');
            const risk = node('div', undefined, 'risk-note');
            const check = node('input'); check.type = 'checkbox'; check.checked = step.riskConfirmed; check.dataset.key = `steps.${index}.riskConfirmed`;
            check.addEventListener('change', () => { step.riskConfirmed = check.checked; changed(); });
            const riskLabel = node('label', undefined, 'check-label'); riskLabel.append(check, node('span', 'I understand and approve the destructive or security-sensitive options in this action.')); risk.append(riskLabel);
            const updateRisk = () => { risk.hidden = !riskFor(step, schema); };
            schema.parameters.forEach(f => {
                let input;
                if (f.choices) { input = node('select'); f.choices.forEach(choice => { const option = node('option', choice); option.value = choice; input.append(option); });
                    const existing = step.parameters[f.name]; if (existing && !f.choices.some(c => c.toLowerCase() === existing.toLowerCase())) { const option = node('option', `${existing} (custom)`); option.value = existing; input.append(option); }
                } else input = node(f.inputKind === 'Multiline' ? 'textarea' : 'input');
                if (f.inputKind === 'Boolean') { input.type = 'checkbox'; input.checked = String(step.parameters[f.name] ?? f.defaultValue).toLowerCase() === 'true'; }
                else { if (f.inputKind === 'Number') input.type = 'number'; if (f.inputKind === 'SecretReference') { input.setAttribute('list', 'secret-references'); input.placeholder = 'secret://name'; input.autocomplete = 'off'; }
                    const value = step.parameters[f.name] ?? f.defaultValue ?? ''; input.value = f.choices ? (f.choices.find(c => c.toLowerCase() === value.toLowerCase()) ?? value) : value; }
                input.addEventListener('input', () => { step.parameters[f.name] = f.inputKind === 'Boolean' ? String(input.checked) : input.value; if (f.isRisky) { step.riskConfirmed = false; check.checked = false; } changed(); updateRisk(); });
                const label = field(`${f.label}${f.isRequired ? ' *' : ''}`, input, `steps.${index}.parameters.${f.name}`);
                if (f.inputKind === 'Boolean') label.className = 'check-label';
                if (f.inputKind === 'Multiline') label.classList.add('wide-field');
                if (f.helpText) label.append(node('span', f.helpText, 'field-help'));
                fields.append(label);
            });
            card.append(fields); updateRisk(); card.append(risk);
            const extras = node('details'); extras.append(node('summary', 'Additional options'));
            const extrasBody = node('div', undefined, 'stack advanced-fields');
            extrasBody.append(node('p', 'For connector-specific options such as argument.0 or header.X-Custom. Existing custom values are preserved. Use secret references for credentials.', 'field-help'));
            Object.keys(step.parameters).filter(key => !schema.parameters.some(f => f.name === key)).forEach(key => {
                const row = node('div', undefined, 'extra-option'); const input = node('textarea'); input.value = step.parameters[key];
                input.addEventListener('input', () => { step.parameters[key] = input.value; changed(); });
                row.append(field(key, input, `steps.${index}.parameters.${key}`), button('Remove', () => { delete step.parameters[key]; changed(); renderActions(); })); extrasBody.append(row);
            });
            const addRow = node('div', undefined, 'action-picker'); const keyInput = node('input'); keyInput.placeholder = 'Parameter name'; keyInput.setAttribute('aria-label', `Additional parameter name for action ${index + 1}`);
            addRow.append(keyInput, button('Add option', () => { const key = keyInput.value.trim(); if (!key || Object.hasOwn(step.parameters, key) || schema.parameters.some(f => f.name === key)) { keyInput.setCustomValidity('Enter a new parameter name.'); keyInput.reportValidity(); return; } Object.defineProperty(step.parameters, key, {value: '', enumerable: true, writable: true, configurable: true}); changed(); renderActions(); }));
            extrasBody.append(addRow); extras.append(extrasBody); card.append(extras); container.append(card);
        });
    }
    function render() {
        all('[data-field]').forEach(input => { input.value = draft[input.dataset.field] ?? ''; input.dataset.key = input.dataset.field; });
        all('[data-event]').forEach(input => input.checked = draft.eventKinds.includes(input.dataset.event));
        triggerDetails(); renderActions(); updateButtons();
    }
    function errors(values) {
        const panel = $('builder-errors'); panel.replaceChildren(node('strong', 'A few things need attention'));
        all('[aria-invalid]').forEach(input => input.removeAttribute('aria-invalid'));
        const list = node('ul');
        Object.entries(values).forEach(([key, message]) => {
            const item = node('li'); const input = all('[data-key]').find(el => el.dataset.key === key);
            if (input) { input.setAttribute('aria-invalid', 'true'); item.append(button(message, () => { showStage(Number(input.closest('[data-stage]').dataset.stage)); let parent = input.parentElement; while (parent) { if (parent.tagName === 'DETAILS') parent.open = true; parent = parent.parentElement; } input.focus(); })); }
            else item.textContent = message;
            list.append(item);
        });
        panel.append(list); panel.hidden = false; panel.focus();
    }
    async function request(handler, extras = {}) {
        busy = true; updateButtons(); $('builder-errors').hidden = true;
        const data = new FormData(); data.set('__RequestVerificationToken', document.querySelector('[name="__RequestVerificationToken"]').value);
        data.set('EditorJson', JSON.stringify(draft)); if (token) data.set('ReviewToken', token);
        Object.entries(extras).forEach(([key, value]) => data.set(key, String(value)));
        try {
            const response = await fetch(`${location.pathname}?handler=${handler}`, {method: 'POST', body: data});
            if (response.redirected || !response.headers.get('content-type')?.includes('application/json')) throw new Error('Your session may have ended. Save your draft, then refresh and sign in again.');
            if (!response.ok) throw new Error(`The request could not complete (${response.status}). Your draft is still here.`);
            const result = await response.json(); if (!result.ok) { token = null; errors(result.errors); return null; }
            if (result.reviewToken) token = result.reviewToken;
            return result;
        } catch (error) { errors({request: error.message}); return null; }
        finally { busy = false; updateButtons(); }
    }
    async function validate() {
        const result = await request('Validate'); if (!result) return false;
        const status = $('validation-result'); status.textContent = 'Configuration is valid. External connections and runtime permissions have not been tested.';
        if (result.canTest && !result.folderExists) status.textContent += ' The watch folder is currently missing or inaccessible to the Agent.';
        if (!result.canTest) status.textContent += ' Attach a folder trigger to enable a real test.';
        status.hidden = false;
        $('review-name').textContent = draft.name;
        $('review-impact').replaceChildren(...result.impact.map(text => node('li', text)));
        $('review-sequence').replaceChildren(...draft.steps.map(step => {
            const item = node('li'); item.append(node('strong', `${step.name} · ${schemaFor(step).displayName}`));
            const detail = node('details'); detail.append(node('summary', 'View settings'));
            const dl = node('dl'); Object.entries(step.parameters).forEach(([key,value]) => dl.append(node('dt', key), node('dd', value))); detail.append(dl); item.append(detail); return item;
        }));
        $('review-test').textContent = testSummary;
        return true;
    }
    all('[data-field]').forEach(input => input.addEventListener('input', () => { draft[input.dataset.field] = input.dataset.field === 'watchId' ? (input.value || null) : input.value; changed(); triggerDetails(); }));
    const events = ['FileCreated', 'FileModified', 'FileDeleted', 'FileRenamed', 'FileDone', 'DirectoryCreated', 'DirectoryModified', 'DirectoryDeleted', 'DirectoryRenamed'];
    events.forEach(kind => { const input = node('input'); input.type = 'checkbox'; input.dataset.event = kind; input.dataset.key = 'eventKinds'; input.addEventListener('change', () => { draft.eventKinds = all('[data-event]:checked').map(el => el.dataset.event); changed(); }); const label = node('label', undefined, 'check-label'); label.append(input, node('span', kind.replace(/([a-z])([A-Z])/g, '$1 $2'))); $('event-kinds').append(label); });
    $('watch-choice').append(new Option('Choose a watch…', '')); boot.watches.filter(w => w.local).forEach(w => $('watch-choice').append(new Option(w.name, w.id)));
    boot.schemas.forEach(schema => $('action-kind').append(new Option(schema.displayName, schema.kind)));
    boot.secrets.forEach(secret => { const option = node('option'); option.value = `secret://${secret}`; $('secret-references').append(option); });
    $('add-action').addEventListener('click', () => { const schema = boot.schemas.find(s => s.kind === $('action-kind').value); const parameters = Object.fromEntries(schema.parameters.filter(f => f.defaultValue !== null).map(f => [f.name, f.defaultValue])); draft.steps.push({id: uuid(), name: schema.displayName, kind: schema.kind, parameters, riskConfirmed: false}); changed(); renderActions(); });
    all('[data-go]').forEach(b => b.addEventListener('click', () => showStage(Number(b.dataset.go))));
    $('previous-stage').addEventListener('click', () => showStage(stage - 1));
    $('next-stage').addEventListener('click', async () => { if (stage === 2 && !await validate()) return; showStage(stage + 1); });
    $('validate-draft').addEventListener('click', validate);
    $('confirm-test').addEventListener('change', updateButtons); $('confirm-activation').addEventListener('change', updateButtons);
    $('sample-file').addEventListener('input', () => { $('confirm-test').checked = false; updateButtons(); });
    $('run-test').addEventListener('click', async () => { const result = await request('TestRun', {SampleFile: $('sample-file').value, ConfirmRealEffects: $('confirm-test').checked}); $('confirm-test').checked = false; updateButtons(); if (!result) return; testSummary = result.succeeded ? 'The real test completed successfully.' : 'The real test failed. Review the results before activating.'; const panel = $('test-results'); panel.className = `message${result.succeeded ? '' : ' error'}`; panel.replaceChildren(node('strong', testSummary), ...result.steps.map(step => node('p', `${step.name}: ${step.outcome} (${step.code})`))); panel.hidden = false; $('review-test').textContent = testSummary; });
    $('activate-draft').addEventListener('click', async () => { const result = await request('Activate', {ConfirmActivation: $('confirm-activation').checked}); if (!result) return; dirty = false; try { localStorage.removeItem(boot.draftKey); } catch { /* Storage can be disabled by the browser. Activation still succeeded. */ } location.assign(result.redirect); });
    $('save-draft').addEventListener('click', () => { try { localStorage.setItem(boot.draftKey, JSON.stringify(draft)); dirty = false; $('draft-status').textContent = 'Draft saved in this browser'; $('draft-banner').hidden = true; } catch { errors({draft: 'Browser storage is unavailable or full. Keep this page open to retain your draft.'}); } });
    $('restore-draft').addEventListener('click', () => { try { const saved = JSON.parse(localStorage.getItem(boot.draftKey)); if (!saved || !Array.isArray(saved.steps) || !Array.isArray(saved.eventKinds) || saved.steps.some(s => !schemaFor(s) || !s.parameters)) throw new Error(); draft = saved; changed(); render(); showStage(0); $('draft-banner').hidden = true; $('version-banner').hidden = draft.expectedVersion === boot.document.expectedVersion; } catch { errors({draft: 'This saved draft could not be restored. Discard it to start again.'}); } });
    $('discard-draft').addEventListener('click', () => { try { localStorage.removeItem(boot.draftKey); $('draft-banner').hidden = true; } catch { errors({draft: 'Browser storage is unavailable.'}); } });
    $('rebase-draft').addEventListener('click', () => { draft.expectedVersion = boot.document.expectedVersion; changed(); $('version-banner').hidden = true; showStage(0); });
    $('builder-form').addEventListener('submit', e => e.preventDefault());
    window.addEventListener('beforeunload', event => { if (dirty) { event.preventDefault(); event.returnValue = ''; } });
    try { $('draft-banner').hidden = !localStorage.getItem(boot.draftKey); } catch { $('draft-status').textContent = 'Browser draft storage unavailable'; }
    $('permission-note').hidden = boot.canManage; render(); showStage(0, false);
})();
