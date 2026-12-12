(function () {
    const tableView = document.getElementById('tableView');
    const calendarView = document.getElementById('calendarView');
    const buttons = document.querySelectorAll('.bk-viewswitch [data-view]');
    const calEl = document.getElementById('calendar');
    let calendar = null;

    function show(view) {
        const isCal = view === 'calendar';
        tableView.hidden = isCal;
        calendarView.hidden = !isCal;
        buttons.forEach(b => b.classList.toggle('active', b.dataset.view === view));
        try { localStorage.setItem('apptView', view); } catch { }

        if (isCal && !calendar) {
            calendar = new FullCalendar.Calendar(calEl, {
                initialView: window.innerWidth < 700 ? 'listMonth' : 'dayGridMonth',
                height: 'auto',
                firstDay: 1,
                headerToolbar: {
                    left: 'prev,next today',
                    center: 'title',
                    right: 'dayGridMonth,timeGridWeek,listMonth'
                },
                events: calEl.dataset.eventsUrl,
                eventTimeFormat: { hour: 'numeric', minute: '2-digit', meridiem: 'short' }
            });
            calendar.render();
        } else if (isCal) {
            calendar.updateSize();
        }
    }

    buttons.forEach(b => b.addEventListener('click', () => show(b.dataset.view)));

    // remember the last choice
    let saved = 'table';
    try { saved = localStorage.getItem('apptView') || 'table'; } catch { }
    show(saved);
})();