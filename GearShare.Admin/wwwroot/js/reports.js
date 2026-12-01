// Renders the operations report charts with the locally served Chart.js.
// The summary tables under each chart hold the same figures, so the page
// stays complete if Chart.js is unavailable.
(function () {
    'use strict';

    if (typeof window.Chart === 'undefined') {
        return;
    }

    // Muted operations palette that matches the Admin status badges.
    var palette = ['#2f4d6b', '#58751a', '#b26a12', '#a82a1f', '#5d626a', '#3f7d7a', '#7a4f8a', '#202329'];
    var statusColors = { Approved: '#17653f', Requested: '#b26a12', Rejected: '#a82a1f', Cancelled: '#8a8f97' };
    window.Chart.defaults.font.family = 'Inter, system-ui, -apple-system, "Segoe UI", sans-serif';
    window.Chart.defaults.color = '#4a4f57';

    document.querySelectorAll('canvas[data-report-chart]').forEach(function (canvas) {
        var data;
        try {
            data = JSON.parse(canvas.getAttribute('data-report-chart'));
        } catch (e) {
            return;
        }

        var horizontal = data.kind === 'horizontalBar';
        var type = horizontal ? 'bar' : data.kind;
        var colors = data.labels.map(function (label, i) { return statusColors[label] || palette[i % palette.length]; });

        new window.Chart(canvas, {
            type: type,
            data: {
                labels: data.labels,
                datasets: [{
                    label: data.unit,
                    data: data.values,
                    backgroundColor: type === 'doughnut' ? colors : palette[0],
                    borderWidth: type === 'doughnut' ? 2 : 0,
                    borderColor: '#ffffff',
                    borderRadius: type === 'doughnut' ? 0 : 6,
                    maxBarThickness: 56
                }]
            },
            options: {
                indexAxis: horizontal ? 'y' : 'x',
                responsive: true,
                maintainAspectRatio: false,
                animation: false,
                plugins: {
                    legend: { display: type === 'doughnut', position: 'bottom', labels: { boxWidth: 12, padding: 16 } }
                },
                scales: type === 'doughnut' ? {} : {
                    x: { beginAtZero: true, ticks: { precision: horizontal ? 0 : undefined } },
                    y: { beginAtZero: true, ticks: { precision: horizontal ? undefined : 0 } }
                }
            }
        });
    });
})();
