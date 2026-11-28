(() => {
    'use strict';
    if (!window.Chart) return;
    const names = ['--accent', '--cyan', '--text', '--muted', '--warn', '--danger', '--border', '--surface-1', '--surface-2'];
    const token = name => getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    const read = () => Object.fromEntries(names.map(name => [name, token(name)]));
    let current = read();
    const mono = token('--font-mono');
    const d = Chart.defaults;
    const apply = () => {
        const c = current;
        d.color = c['--muted'];
        d.borderColor = c['--border'];
        d.plugins.legend.labels.color = c['--text'];
        Object.assign(d.plugins.tooltip, { backgroundColor: c['--surface-2'], borderColor: c['--border'], titleColor: c['--text'], bodyColor: c['--text'] });
        d.scale.grid.color = c['--border'];
        d.scale.ticks.color = c['--muted'];
        // Radar uses a radial scale whose lines and point labels are configured separately.
        Object.assign(d.scales.radialLinear.grid, { color: c['--border'] });
        Object.assign(d.scales.radialLinear.angleLines, { color: c['--border'] });
        d.scales.radialLinear.pointLabels.color = c['--text'];
    };
    d.font.family = mono;
    d.font.size = 12;
    d.plugins.legend.labels.boxWidth = 12;
    Object.assign(d.plugins.tooltip, { borderWidth: 1, titleFont: { family: mono }, bodyFont: { family: mono }, padding: 10, cornerRadius: 6 });
    d.scales.radialLinear.pointLabels.font = { family: mono, size: 12 };
    d.scales.radialLinear.ticks.backdropColor = 'transparent';
    d.animation.duration = document.documentElement.classList.contains('motion-off') ? 0 : 400;
    apply();
    const calm = () => { if (document.documentElement.classList.contains('vt-calm')) Object.values(Chart.instances).forEach(chart => { chart.stop(); chart.update('none'); }); };
    addEventListener('pagereveal', calm);
    document.addEventListener('DOMContentLoaded', calm);
    // Series differ by colour and dash pattern, so lines stay distinguishable without colour.
    const palette = ['--accent', '--cyan', '--text', '--muted'];
    const dashes = [[], [6, 4], [2, 3], [10, 3, 2, 3]];
    window.ChartTheme = {
        token,
        fill: name => token(name) + '2e', // hex token + ~18% alpha
        series: i => { const colour = current[palette[i % 4]]; return { borderColor: colour, backgroundColor: colour, borderDash: dashes[Math.floor(i / 4) % 4], pointRadius: 3, borderWidth: 2 }; }
    };
    addEventListener('themechange', () => {
        const old = current, swaps = new Map();
        current = read();
        names.forEach(name => { swaps.set(old[name], current[name]); swaps.set(old[name] + '2e', current[name] + '2e'); });
        const swap = value => Array.isArray(value) ? value.map(swap) : swaps.get(value) ?? value;
        apply();
        Object.values(Chart.instances).forEach(chart => {
            chart.data.datasets.forEach(set => ['borderColor', 'backgroundColor', 'pointBackgroundColor', 'pointBorderColor'].forEach(key => { if (key in set) set[key] = swap(set[key]); }));
            chart.update('none');
        });
    });
})();
