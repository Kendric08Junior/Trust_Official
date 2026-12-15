
(function () {
    const aiBubble = document.getElementById("aiChatBubble");
    const aiDrawer = document.getElementById("aiChatDrawer");
    const closeBtn = document.getElementById("closeAiChat");
    const chatInput = document.getElementById("chatInput");
    const sendBtn = document.getElementById("sendChat");
    const chatMessages = document.getElementById("chatMessages");
    const faqButtons = document.querySelectorAll(".faq-btn");
    const voiceBtn = document.getElementById("voiceChatBtn");

    if (!aiBubble || !aiDrawer || !chatMessages ||
        !chatInput || !sendBtn) return;

    let isSending = false;

    
    const tokenInput = document.querySelector(
        'input[name="__RequestVerificationToken"]'
    );

    const token = tokenInput ? tokenInput.value : "";

    
    aiBubble.addEventListener("click", function () {
        aiDrawer.classList.toggle("d-none");

        if (!chatMessages.dataset.initialized) {
            appendMessage(
                "Hello! 👋 Welcome to TRUST Market!\n\n" +
                "I'm your TRUST assistant. I can help you with buying, " +
                "selling, accounts, messaging and marketplace safety.\n\n" +
                "What can I help you with today?",
                "ai"
            );

            chatMessages.dataset.initialized = "true";
        }

        chatInput.focus();
    });

    
    if (closeBtn) {
        closeBtn.addEventListener("click", function () {
            aiDrawer.classList.add("d-none");
        });
    }

    
    function appendMessage(message, sender) {
        const div = document.createElement("div");

        div.textContent = message;
        div.className = sender === "user"
            ? "user-msg"
            : "ai-msg";

        chatMessages.appendChild(div);
        chatMessages.scrollTop = chatMessages.scrollHeight;

        return div;
    }

    
    function showTyping() {
        const typing = document.createElement("div");

        typing.className = "ai-msg typing-indicator";
        typing.textContent = "TRUST Assistant is thinking...";

        chatMessages.appendChild(typing);
        chatMessages.scrollTop = chatMessages.scrollHeight;

        return typing;
    }

    
    async function sendToAI(message) {

        message = message.trim();

        if (!message || isSending) return;

        appendMessage(message, "user");

        chatInput.value = "";
        isSending = true;
        sendBtn.disabled = true;

        const typing = showTyping();

        try {

            if (!token) {
                throw new Error(
                    "Security token missing. Please refresh the page."
                );
            }

            const response = await fetch("/AiChat/SendMessage", {
                method: "POST",

                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": token
                },

                body: JSON.stringify({
                    message: message
                })
            });

            const data = await response.json();

            typing.remove();

            if (!response.ok) {
                throw new Error(
                    data.reply || "Unable to process your request."
                );
            }

            appendMessage(
                data.reply || "I couldn't generate a response.",
                "ai"
            );

        } catch (error) {

            typing.remove();

            console.error("TRUST AI Error:", error);

            appendMessage(
                "I'm having trouble connecting right now. " +
                "Please try again in a moment or visit our Support section.",
                "ai"
            );

        } finally {

            isSending = false;
            sendBtn.disabled = false;
            chatInput.focus();

        }
    }

    // Send button
    sendBtn.addEventListener("click", function () {
        sendToAI(chatInput.value);
    });

    // Enter key
    chatInput.addEventListener("keydown", function (e) {
        if (e.key === "Enter" && !e.shiftKey) {
            e.preventDefault();
            sendBtn.click();
        }
    });

    
    faqButtons.forEach(function (btn) {

        btn.addEventListener("click", function () {

            const question = btn.textContent.trim();

            sendToAI(question);

        });

    });

    
    const Recognition =
        window.SpeechRecognition ||
        window.webkitSpeechRecognition;

    if (Recognition && voiceBtn) {

        const recognition = new Recognition();

        recognition.lang = "en-ZA";
        recognition.interimResults = false;
        recognition.continuous = false;

        voiceBtn.addEventListener("click", function () {

            try {
                recognition.start();
                voiceBtn.disabled = true;
                voiceBtn.innerHTML = "Listening...";
            } catch (error) {
                console.error(error);
            }

        });

        recognition.addEventListener("result", function (e) {

            const transcript =
                e.results[0][0].transcript;

            chatInput.value = transcript;

            sendToAI(transcript);

        });

        recognition.addEventListener("end", function () {

            voiceBtn.disabled = false;
            voiceBtn.innerHTML =
                '<i class="bi bi-mic-fill"></i>';

        });

        recognition.addEventListener("error", function (e) {

            console.error("Voice recognition:", e.error);

            voiceBtn.disabled = false;
            voiceBtn.innerHTML =
                '<i class="bi bi-mic-fill"></i>';

        });

    } else if (voiceBtn) {

        voiceBtn.style.display = "none";

    }

})();
