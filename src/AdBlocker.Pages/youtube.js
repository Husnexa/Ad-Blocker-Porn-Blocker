// Closes YouTube's note about ad blockers and lets the video go on. The style has hidden the note already.
// Where YouTube shows it in place of the video, it stays: there is nothing behind it.
(() => {
  const notes = document.getElementsByTagName('ytd-enforcement-message-view-model'), done = new WeakSet();
  const goOn = left => {
    const video = document.querySelector('#movie_player video, video.html5-main-video');
    if (video?.paused && !video.ended) video.play().catch(() => { });
    else if (left > 0) setTimeout(goOn, 200, left - 1); // it may be stopped a moment after the note
  };
  setInterval(() => {
    for (const note of notes) {
      const box = note.closest('tp-yt-paper-dialog');
      if (!box || done.has(note) || box.style.display === 'none' && !box.opened) continue;
      done.add(note);
      if (typeof box.close === 'function') box.close(); else box.remove();
      // The same note can be shown again later.
      setTimeout(() => done.delete(note), 1500);
      for (const shade of document.querySelectorAll('tp-yt-iron-overlay-backdrop')) shade.remove();
      goOn(10);
    }
  }, 300);
})();
