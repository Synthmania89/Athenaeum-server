<img src="logo.webp" width="120" align="right" alt="">

# Athenaeum Companion

*Where were we?* Somebody who read the book with you, up to your page and not a line further.

<img src="../../docs/images/companion.webp" alt="The companion beside an open book: who is who, from what the book said so far">

- **The story so far**, when you come back after two months.
- **Who is who**: each person, and what the book said of them, chapter after chapter.
- **A few lines for each chapter** that you finished.
- **Questions**: *who is that old man?* Choose words in the text and ask about them.

It is beside the text, beside the player for an audiobook that is linked to its text, and on the page of a book that you have begun.

**The end is safe.** It is the server that protects it, not a polite request: a chapter that you have not finished is never read for you, and what is sent for a question stops at your letter.

**It is off until an administrator chooses where the thinking is done**, in *Administration › Plugins › Athenaeum Companion*:

| | What it needs | What leaves the house |
|---|---|---|
| **[Ollama](https://ollama.com)** | a computer of the house with some memory; free | nothing |
| **Whatever speaks like OpenAI**: OpenAI, Mistral, Groq, OpenRouter, or LM Studio and llama.cpp at home | their address, a key of yours | the pages that somebody has read, when it is not at home |
| **Anthropic** | a key of yours | the pages that somebody has read |

- **A limit for the month** that is never passed: before each request, the most that it can cost is counted. Give the prices of the model, which are on the page of the service. Without them it waits.
- **Everybody is asked first** when the pages leave the house. Neither their name, nor their notes, nor their other books go with them.
- Chapters are read once for the whole house. Those notes are kept on the server, and can be forgotten with one press. No question is kept.

A model can be wrong. A bigger one is wrong less often. On a small computer, a model of 7 to 9 billion parameters does well; `qwen3:8b` or `gemma3:12b` are places to start.

It needs Athenaeum Server 4.1 or later, and comes from the catalogue: **Administration › Plugins**.
