
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TRUST.Controllers
{
    [Route("AiChat")]
    public class AiChatController : Controller
    {
        public class AiRequest
        {
            public string Message { get; set; }
        }

        public class AiResponse
        {
            public string Reply { get; set; }
            public bool Success { get; set; }
        }

        private class Intent
        {
            public string[] Keywords { get; set; }
            public string Answer { get; set; }
        }

        private readonly List<Intent> _intents = new()
        {
            new Intent
            {
                Keywords = new[]
                {
                    "sell item", "sell something", "post an ad",
                    "upload product", "list item", "put something up for sale",
                    "how to become a seller"
                },
                Answer = "To sell on TRUST Market:\n\n" +
                         "1. Open your profile menu.\n" +
                         "2. Select 'Switch to Seller'.\n" +
                         "3. Click 'Sell Item' in the navbar.\n" +
                         "4. Complete your product details and submit your advertisement.\n\n" +
                         "Make sure your email is verified before posting."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "open chat", "start chat", "send message",
                    "message seller", "contact buyer", "chat with",
                    "where are my chats"
                },
                Answer = "To start a conversation:\n\n" +
                         "1. Open the Chats section in the navbar.\n" +
                         "2. Select the conversation or user you want to contact.\n" +
                         "3. Type your message and send it.\n\n" +
                         "Remember to keep your transactions and communication safe."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "flash", "flash sale", "what is flash",
                    "limited time items"
                },
                Answer = "TRUST Flash is a marketplace feature for discovering " +
                         "items highlighted for a limited period. Open 'Flash' " +
                         "from the navigation menu to explore available listings."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "create account", "register", "sign up",
                    "new account", "join trust"
                },
                Answer = "Creating an account is easy!\n\n" +
                         "1. Click 'Sign up' in the navigation bar.\n" +
                         "2. Enter your registration details.\n" +
                         "3. Complete the registration process.\n" +
                         "4. Confirm your email address when prompted.\n\n" +
                         "Welcome to TRUST Market!"
            },

            new Intent
            {
                Keywords = new[]
                {
                    "forgot password", "reset password",
                    "change password", "password recovery"
                },
                Answer = "If you have forgotten your password, visit the login " +
                         "page and look for the password recovery option. " +
                         "Follow the instructions provided there."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "saved items", "saved products", "bookmarks",
                    "where are my saved items"
                },
                Answer = "To view your saved products:\n\n" +
                         "1. Open your profile menu.\n" +
                         "2. Select 'Saved'.\n" +
                         "3. Your saved listings will be displayed there.\n\n" +
                         "This option is available in Buyer mode."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "switch role", "switch account", "buyer mode",
                    "seller mode", "change mode", "switch to buyer",
                    "switch to seller"
                },
                Answer = "You can switch between Buyer and Seller modes.\n\n" +
                         "1. Click your profile picture in the top-right corner.\n" +
                         "2. Find the role-switching option.\n" +
                         "3. Select 'Switch to Buyer' or 'Switch to Seller'.\n\n" +
                         "Your navigation options will change depending on your mode."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "explore", "find products", "browse products",
                    "search products", "look for items", "find an item"
                },
                Answer = "To discover products on TRUST Market:\n\n" +
                         "1. Open the Explore page.\n" +
                         "2. Browse available listings.\n" +
                         "3. Use the search bar to find specific products.\n" +
                         "4. Open a listing to see its available details."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "safety checker", "check safety", "is seller safe",
                    "avoid scams", "scam", "fraud", "safe transaction",
                    "is trust safe"
                },
                Answer = "Your safety matters on TRUST Market!\n\n" +
                         "You can access the Safety Checker through your profile menu.\n\n" +
                         "Some important safety practices:\n" +
                         "• Never share your password or OTP.\n" +
                         "• Be careful with unusually cheap offers.\n" +
                         "• Verify the item before making payment.\n" +
                         "• Meet in a safe public location when arranging in-person deals.\n" +
                         "• Never rely on screenshots as proof of payment."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "my purchases", "purchase history",
                    "items purchased", "where are my purchases"
                },
                Answer = "You can access your Purchases section from your profile menu.\n\n" +
                         "Open your profile picture and select 'Purchases'."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "edit profile", "change profile", "update details",
                    "change profile picture", "update profile picture"
                },
                Answer = "To update your profile:\n\n" +
                         "1. Click your profile picture.\n" +
                         "2. Select 'Edit profile'.\n" +
                         "3. Update the information available to you.\n" +
                         "4. Save your changes."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "verify email", "email verification",
                    "confirm email", "verification email"
                },
                Answer = "Email verification helps protect your TRUST Market account.\n\n" +
                         "If your email is not verified, use the 'Confirm now' " +
                         "link displayed in the notification below the navigation bar."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "contact support", "help desk", "customer support",
                    "report problem", "need help", "technical problem"
                },
                Answer = "We're here to help!\n\n" +
                         "Open your profile menu and select 'Support' to access " +
                         "the TRUST Market support section."
            },

            new Intent
            {
                Keywords = new[]
                {
                    "what is trust", "about trust", "what is trust market",
                    "what does trust do"
                },
                Answer = "TRUST Market is a marketplace designed to connect " +
                         "buyers and sellers while making online buying and " +
                         "selling safer and more convenient.\n\n" +
                         "You can explore listings, communicate with other users, " +
                         "save items and advertise products."
            }
        };

        private static string Normalize(string message)
        {
            message = message.ToLowerInvariant();

            message = Regex.Replace(
                message,
                @"[^\p{L}\p{N}\s]",
                " "
            );

            return Regex.Replace(message, @"\s+", " ").Trim();
        }

        private Intent FindBestMatch(string message)
        {
            var normalized = Normalize(message);

            var words = normalized
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 2)
                .Distinct()
                .ToHashSet();

            Intent bestIntent = null;
            double highestScore = 0;

            foreach (var intent in _intents)
            {
                double score = 0;

                foreach (var keyword in intent.Keywords)
                {
                    var normalizedKeyword = Normalize(keyword);

                    // Exact phrase matches receive a higher score.
                    if (normalized.Contains(normalizedKeyword))
                    {
                        score += 5 + normalizedKeyword.Split(' ').Length;
                        continue;
                    }

                    // Partial keyword matching.
                    var keywordWords = normalizedKeyword.Split(' ');

                    foreach (var word in keywordWords)
                    {
                        if (words.Contains(word))
                            score += 2;
                    }
                }

                if (score > highestScore)
                {
                    highestScore = score;
                    bestIntent = intent;
                }
            }

            return highestScore >= 2 ? bestIntent : null;
        }

        [HttpPost("SendMessage")]
        [ValidateAntiForgeryToken]
        public IActionResult SendMessage([FromBody] AiRequest request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.Message))
            {
                return BadRequest(new AiResponse
                {
                    Success = false,
                    Reply = "Please type a question so I can help you."
                });
            }

            if (request.Message.Length > 500)
            {
                return BadRequest(new AiResponse
                {
                    Success = false,
                    Reply = "Please keep your question under 500 characters."
                });
            }

            string message = Normalize(request.Message);

            // Greetings
            if (new[] { "hi", "hello", "hey", "good morning",
                        "good afternoon", "good evening" }.Contains(message))
            {
                return Ok(new AiResponse
                {
                    Success = true,
                    Reply = "Hello! 👋 Welcome to TRUST Market!\n\n" +
                            "I'm your TRUST assistant. I can help you with " +
                            "buying, selling, messaging, account settings and marketplace safety.\n\n" +
                            "What would you like help with today?"
                });
            }

            // Thanks
            if (message.Contains("thank"))
            {
                return Ok(new AiResponse
                {
                    Success = true,
                    Reply = "You're very welcome! 😊 I'm always here to help. " +
                            "Is there anything else about TRUST Market you'd like to know?"
                });
            }

            // Help request
            if (message.Contains("what can you do") ||
                message == "help" ||
                message.Contains("how can you help"))
            {
                return Ok(new AiResponse
                {
                    Success = true,
                    Reply = "I can help you with:\n\n" +
                            "🛍️ Selling and exploring products\n" +
                            "💬 Chats and messaging\n" +
                            "👤 Account registration and settings\n" +
                            "🔄 Switching between Buyer and Seller modes\n" +
                            "🔖 Saved items and purchases\n" +
                            "🛡️ Marketplace safety\n\n" +
                            "Ask me a question in your own words!"
                });
            }

            var match = FindBestMatch(message);

            if (match == null)
            {
                return Ok(new AiResponse
                {
                    Success = true,
                    Reply = "I'm not completely sure I understand that question. 🤔\n\n" +
                            "I'm currently specialised in helping with TRUST Market.\n\n" +
                            "Try asking me about:\n" +
                            "• How to sell an item\n" +
                            "• How to contact a seller\n" +
                            "• How to switch account modes\n" +
                            "• How to stay safe when buying\n" +
                            "• How to manage your account\n\n" +
                            "You can also visit the Support section for additional assistance."
                });
            }

            string reply = match.Answer;

            // Role-aware guidance
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Seller") &&
                    match.Answer.Contains("Buyer mode"))
                {
                    reply += "\n\nYou're currently using Seller mode.";
                }
                else if (User.IsInRole("Buyer") &&
                         match.Answer.Contains("Seller"))
                {
                    reply += "\n\nYou're currently using Buyer mode.";
                }
            }

            return Ok(new AiResponse
            {
                Success = true,
                Reply = reply
            });
        }
    }
}
