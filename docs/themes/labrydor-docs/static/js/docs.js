(function () {
  const sidebar = document.getElementById("docsSidebar");
  const toggle = document.getElementById("docsMenuToggle");
  if (toggle && sidebar) {
    toggle.addEventListener("click", function () {
      sidebar.classList.toggle("open");
    });
    document.addEventListener("click", function (e) {
      if (sidebar.classList.contains("open") && !sidebar.contains(e.target) && e.target !== toggle) {
        sidebar.classList.remove("open");
      }
    });
  }

  // Copy buttons for code blocks
  document.querySelectorAll(".docs-article pre").forEach(function (pre) {
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = "docs-copy-btn";
    btn.textContent = "Copy";
    btn.addEventListener("click", function () {
      const code = pre.querySelector("code");
      const text = code ? code.innerText : pre.innerText;
      navigator.clipboard.writeText(text).then(function () {
        btn.textContent = "Copied";
        setTimeout(function () { btn.textContent = "Copy"; }, 1500);
      });
    });
    pre.appendChild(btn);
  });

  // Client-side search
  const input = document.getElementById("docsSearchInput");
  const results = document.getElementById("docsSearchResults");
  if (!input || !results) return;

  let index = null;
  async function loadIndex() {
    if (index) return index;
    try {
      const base = document.querySelector("link[rel='stylesheet']")?.getAttribute("href")?.replace(/css\/docs\.css.*$/, "") || "/";
      const res = await fetch(base + "index.json");
      if (res.ok) index = await res.json();
    } catch (_) {
      index = [];
    }
    return index || [];
  }

  input.addEventListener("input", async function () {
    const q = input.value.trim().toLowerCase();
    if (!q) {
      results.classList.remove("open");
      results.innerHTML = "";
      return;
    }
    const data = await loadIndex();
    const matches = data.filter(function (item) {
      return (item.title && item.title.toLowerCase().includes(q)) ||
             (item.description && item.description.toLowerCase().includes(q)) ||
             (item.content && item.content.toLowerCase().includes(q));
    }).slice(0, 8);

    if (matches.length === 0) {
      results.innerHTML = '<div class="docs-search-empty">No matching documentation pages.</div>';
    } else {
      results.innerHTML = matches.map(function (m) {
        return '<a class="docs-search-item" href="' + m.url + '">' +
               '<strong>' + escapeHtml(m.title) + '</strong>' +
               '<span>' + escapeHtml(m.description || m.section || "") + '</span>' +
               '</a>';
      }).join("");
    }
    results.classList.add("open");
  });

  document.addEventListener("click", function (e) {
    if (!results.contains(e.target) && e.target !== input) {
      results.classList.remove("open");
    }
  });

  function escapeHtml(str) {
    return String(str).replace(/[&<>"']/g, function (c) {
      return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c];
    });
  }
})();
