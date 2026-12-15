// @ts-nocheck
class RegisterForm {
    constructor() {
        this.currentStep = 0;
        this.steps = document.querySelectorAll(".step");
        this.progressBar = document.getElementById("progressBar");
        this.stepIndicator = document.getElementById("stepIndicator");
        this.form = document.getElementById("signupForm");

        if (!this.form || this.steps.length === 0) {
            console.error("RegisterForm: form or steps not found");
            return;
        }
        this.init();
    }

    init() {
        this.bindEvents();
        this.bindLocation();
        this.showStep(this.currentStep);
    }

    bindEvents() {
        var photo = document.getElementById("ProfilePicture");
        if (photo) {
            photo.addEventListener("change", (e) => {
                this.previewImage(e, "profilePreview");
            });
        }

        var password = document.getElementById("Password");
        if (password) {
            password.addEventListener("input", (e) => {
                this.updateStrength(e.target.value);
            });
        }

        // Buyer / Seller buttons
        document.querySelectorAll("[data-role]").forEach((btn) => {
            btn.addEventListener("click", () => this.selectRole(btn.dataset.role));
        });

        // Back / Next buttons
        document.querySelectorAll("[data-action]").forEach((btn) => {
            btn.addEventListener("click", () => {
                if (btn.dataset.action === "next") this.nextStep();
                else if (btn.dataset.action === "prev") this.prevStep();
            });
        });
    }

    // Province -> town dropdowns. The chosen value is saved as "Town, Province" in the hidden Location field.
    bindLocation() {
        var prov = document.getElementById("provinceSelect");
        var town = document.getElementById("townSelect");
        var hidden = document.getElementById("Location");
        var dataEl = document.getElementById("saLocations");
        var data = dataEl ? JSON.parse(dataEl.textContent) : null;
        if (!prov || !town || !hidden || !data) return;

        Object.keys(data).forEach((p) => prov.add(new Option(p, p)));

        var fillTowns = (p, selected) => {
            town.innerHTML = '<option value="">Choose town / area...</option>';
            (data[p] || []).forEach((t) => town.add(new Option(t, t)));
            town.disabled = !p;
            if (selected) town.value = selected;
        };

        var sync = () => {
            hidden.value = prov.value && town.value ? town.value + ", " + prov.value : "";
        };

        prov.addEventListener("change", () => { fillTowns(prov.value); sync(); });
        town.addEventListener("change", sync);

        // if the page reloads after an error, put the choice back
        var saved = hidden.value || "";
        var i = saved.lastIndexOf(", ");
        if (i > 0) {
            var p = saved.substring(i + 2);
            if (data[p]) { prov.value = p; fillTowns(p, saved.substring(0, i)); }
        }
    }

    showStep(step) {
        this.steps.forEach((s, i) => s.classList.toggle("active", i === step));

        const percent = ((step + 1) / this.steps.length) * 100;
        if (this.progressBar) this.progressBar.style.width = percent + "%";
        if (this.stepIndicator) this.stepIndicator.innerText = `Step ${step + 1} of ${this.steps.length}`;
    }

    selectRole(role) {
        document.getElementById("UserRole").value = role;

        document.querySelectorAll("[data-role]").forEach(btn => {
            btn.classList.toggle("btn-selected", btn.dataset.role === role);
        });

        this.form.submit();
    }

    // Returns an error message, or "" if the current step is fine
    getStepError() {
        const current = this.steps[this.currentStep];
        const val = (id) => {
            var el = current.querySelector("#" + id);
            return el ? (el.value || "").trim() : "";
        };
        const has = (id) => !!current.querySelector("#" + id);

        if (has("FirstName") && !/^[a-zA-Z\s]{2,}$/.test(val("FirstName")))
            return "Enter a valid first name";

        if (has("LastName") && !/^[a-zA-Z\s]{2,}$/.test(val("LastName")))
            return "Enter a valid last name";

        if (has("Email") && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(val("Email")))
            return "Enter a valid email";

        if (has("PhoneNumber") && !/^(0|\+27)[6-8]\d{8}$/.test(val("PhoneNumber")))
            return "Enter a valid SA phone number";

        if (has("Password")) {
            const p = val("Password");
            if (p.length < 8 || !/[A-Za-z]/.test(p) || !/\d/.test(p))
                return "Password must be 8+ characters with letters and numbers";
        }

        if (has("ConfirmPassword") && val("ConfirmPassword") !== document.getElementById("Password").value)
            return "Passwords do not match";

        if (has("ProfilePicture") && document.getElementById("ProfilePicture").files.length === 0)
            return "Upload a profile picture";

        if (has("Location") && val("Location").length < 3)
            return "Choose your province and town";

        return "";
    }

    nextStep() {
        try {
            const error = this.getStepError();
            if (error) {
                alert(error);
                return;
            }
            if (this.currentStep < this.steps.length - 1) {
                this.currentStep++;
                this.showStep(this.currentStep);
            }
            // The last step is the Buyer/Seller choice, which submits via selectRole()
        } catch (err) {
            console.error("nextStep error:", err);
        }
    }

    prevStep() {
        if (this.currentStep > 0) {
            this.currentStep--;
            this.showStep(this.currentStep);
        }
    }

    previewImage(e, targetId) {
        const file = e.target.files[0];
        if (file) {
            const img = document.getElementById(targetId);
            img.src = URL.createObjectURL(file);
            img.style.display = "block";
        }
    }

    updateStrength(val) {
        let strength = 0;
        if (val.length >= 8) strength += 33;
        if (/[A-Za-z]/.test(val)) strength += 33;
        if (/\d/.test(val)) strength += 34;

        const bar = document.getElementById("strengthBar");
        if (bar) {
            bar.style.width = strength + "%";
            bar.style.background = strength < 60 ? "#dc3545" : strength < 100 ? "#ffc107" : "#28a745";
        }
    }
}

document.addEventListener("DOMContentLoaded", () => {
    new RegisterForm();
});