// Blazor replaces the element only when the ordered list of sources changes.
(() => {
    const visibility = new IntersectionObserver(entries => {
        for (const entry of entries) {
            if (entry.target.isConnected) entry.target.setVisible(entry.isIntersecting);
        }
    });

    function coverRatio(images) {
        // Median in log space gives portrait and landscape crops equal weight.
        const ratios = images.map(img => img.naturalWidth / img.naturalHeight).sort((a, b) => a - b);
        const middle = Math.floor(ratios.length / 2);
        return ratios.length % 2 ? ratios[middle] : Math.sqrt(ratios[middle - 1] * ratios[middle]);
    }

    customElements.define("ticket-cover", class extends HTMLElement {
        connectedCallback() {
            this.addEventListener("load", this, true);
            this.addEventListener("error", this, true);
            visibility.observe(this);
        }

        disconnectedCallback() {
            visibility.unobserve(this);
            this.removeEventListener("load", this, true);
            this.removeEventListener("error", this, true);
            this.setVisible(false);
            clearTimeout(this.deadline);
            this.deadline = null;
        }

        setVisible(visible) {
            this.classList.toggle("playing", visible);
            clearInterval(this.interval);
            this.interval = null;
            if (visible) this.handleEvent();
        }

        handleEvent() {
            const images = Array.from(this.children);
            if (!images.length) return;
            this.slides = images.filter(img => img.complete && img.naturalWidth && img.naturalHeight);
            if (!this.current && images.some(img => !img.complete)) {
                // A slow remote image must not hold up the working ones indefinitely.
                if (this.slides.length && !this.deadline)
                    this.deadline = setTimeout(() => this.start(), 1500);
                return;
            }
            this.start();
        }

        start() {
            clearTimeout(this.deadline);
            this.deadline = null;
            if (!this.slides.length) {
                this.hidden = true;
                return;
            }
            if (!this.current) {
                this.style.aspectRatio = coverRatio(this.slides);
                this.current = this.slides[0];
                this.current.classList.add("current");
            }
            if (this.slides.length > 1 && !this.interval && this.classList.contains("playing")) {
                this.interval = setInterval(() => {
                    this.querySelector(".previous")?.classList.remove("previous");
                    this.current.classList.replace("current", "previous");
                    this.current = this.slides[(this.slides.indexOf(this.current) + 1) % this.slides.length];
                    this.current.classList.add("current");
                }, 5000);
            }
        }
    });
})();
