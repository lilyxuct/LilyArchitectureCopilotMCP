import { useEffect, useState } from "react";
import "./App.css";
import SignIn from "./SignIn";
import { apiFetch } from "./apiFetch";

async function readResponse(response) {
  if (!response.ok) {
    const body = await response.text();
    throw new Error(body || `Request failed: ${response.status}`);
  }

  return response.json();
}

export default function App() {
  const [file, setFile] = useState(null);
  const [question, setQuestion] = useState("");
  const [result, setResult] = useState(null);
  const [uploadStatus, setUploadStatus] = useState("");
  const [error, setError] = useState("");
  const [uploading, setUploading] = useState(false);
  const [asking, setAsking] = useState(false);
  const [files, setFiles] = useState([]);
const [jobs, setJobs] = useState([]);
const [histories, setHistories] = useState({});

useEffect(() => {
const active = jobs.filter(
  (job) =>
    job.state === "uploading" ||
    job.state === "queued" ||
    job.state === "processing"
);

  if (active.length === 0) return;

  const timer = setTimeout(async () => {
    const updates = await Promise.all(
      active.map(async (job) => {
        try {
          const response = await apiFetch(`/api/documents/${job.jobId}`);
          return { ...job, ...(await readResponse(response)), error: null };
        } catch (pollError) {
          return { ...job, error: `Status check failed: ${pollError.message}` };
        }
      })
    );

    setJobs((current) =>
      current.map((job) =>
        updates.find((update) => update.jobId === job.jobId) ?? job
      )
    );
  }, 3000);

  return () => clearTimeout(timer);
}, [jobs]);

async function uploadDocument(event) {
  event.preventDefault();

  if (files.length === 0) {
    setError("Choose at least one PDF.");
    return;
  }

  setError("");
  setUploading(true);

  try {
    for (const selection of files) {
      const { file, requestKey } = selection;
      const form = new FormData();
      form.append("file", file);

      try {
        const response = await apiFetch("/api/documents", {
          method: "POST",
          headers: {
            // Reused if the user clicks Upload again without reselecting files.
            "Idempotency-Key": requestKey,
          },
          body: form,
        });

        const job = await readResponse(response);

        setJobs((current) => {
          // Replace a previous failure for this request, and avoid showing
          // the same server job twice for identical content.
          const remaining = current.filter(
            (item) =>
              item.requestKey !== requestKey &&
              item.jobId !== job.jobId
          );

          return [...remaining, { ...job, requestKey }];
        });
      } catch (uploadError) {
        setJobs((current) => {
          const remaining = current.filter(
            (item) => item.requestKey !== requestKey
          );

          return [
            ...remaining,
            {
              jobId: requestKey,
              requestKey,
              fileName: file.name,
              state: "upload failed",
              error: uploadError.message,
            },
          ];
        });
      }
    }
  } finally {
    setUploading(false);
  }
}
  async function askQuestion(event) {
    event.preventDefault();

    if (!question.trim()) {
      setError("Enter a question.");
      return;
    }

    setError("");
    setResult(null);
    setAsking(true);

    try {
      const response = await apiFetch("/api/chat", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ question }),
      });

      setResult(await readResponse(response));
    } catch (error) {
      setError(`Question failed: ${error.message}`);
    } finally {
      setAsking(false);
    }
  }

  // Fetch on demand so completed jobs can show newly recorded duplicate events.
async function loadHistory(jobId) {
  setHistories((current) => ({
    ...current,
    [jobId]: {
      ...current[jobId],
      loading: true,
      error: null,
    },
  }));

  try {
    const response = await apiFetch(`/api/documents/${jobId}/history`);
    const data = await readResponse(response);

    setHistories((current) => ({
      ...current,
      [jobId]: {
        events: data.events,
        loading: false,
        error: null,
      },
    }));
  } catch (historyError) {
    setHistories((current) => ({
      ...current,
      [jobId]: {
        ...current[jobId],
        loading: false,
        error: `History failed: ${historyError.message}`,
      },
    }));
  }
}

  return (
    <main>
      <h1>Architecture Assistant</h1>
      <SignIn />
<section>
  <h2>Upload PDFs</h2>

  <form onSubmit={uploadDocument}>
    <input
      type="file"
      accept=".pdf,application/pdf"
      multiple
     onChange={(event) =>
     setFiles(
    Array.from(event.target.files ?? [], (file) => ({
      file,
      requestKey: crypto.randomUUID(),
    }))
  )
}
    />
    <button disabled={uploading}>
      {uploading ? "Uploading..." : "Upload and queue"}
    </button>
  </form>
<ul>
  {jobs.map((job) => {
    const history = histories[job.jobId];

    return (
      <li key={job.jobId}>
        {job.fileName}: {job.state}
        {job.chunks != null && ` — ${job.chunks} chunks`}
        {job.error && ` — ${job.error}`}

        {job.state !== "upload failed" && (
          <div>
            <button
              type="button"
              disabled={history?.loading}
              onClick={() => loadHistory(job.jobId)}
            >
              {history?.loading
                ? "Loading..."
                : history?.events
                  ? "Refresh history"
                  : "View history"}
            </button>

            {history?.error && <p role="alert">{history.error}</p>}

            {history?.events && (
              <table>
                <thead>
                  <tr>
                    <th>Time</th>
                    <th>Event</th>
                    <th>Details</th>
                  </tr>
                </thead>
                <tbody>
                  {history.events.map((event) => (
                    <tr key={event.eventId}>
                      <td>
                        {new Date(event.occurredAt).toLocaleString()}
                      </td>
                      <td>{event.eventType}</td>
                      <td>{event.details ?? ""}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        )}
      </li>
    );
  })}
</ul>
</section>

      <section>
        <h2>Ask a question</h2>

        <form onSubmit={askQuestion}>
         <textarea
  value={question}
  onChange={(event) => setQuestion(event.target.value)}
  onKeyDown={(event) => {
    if (
      event.key === "Enter" &&
      !event.shiftKey &&
      !event.nativeEvent.isComposing
    ) {
      event.preventDefault();

      // Submit through the form so the existing validation is reused.
      if (!asking) {
        event.currentTarget.form.requestSubmit();
      }
    }
  }}
  placeholder="Ask an architecture question..."
  rows={4}
/>
          <button disabled={asking}>
            {asking ? "Thinking..." : "Ask"}
          </button>
        </form>
      </section>

      {error && <p role="alert" className="error">{error}</p>}

      {result && (
        <section>
          <h2>Answer</h2>
          <p className="preserve-lines">{result.answer}</p>

       <h3>Retrieved PDF sources ({result.pdfBackend})</h3>
          {result.pdfSources.length === 0 ? (
            <p>No sufficiently relevant PDF passages found.</p>
          ) : (
            <ul>
              {result.pdfSources.map((source, index) => (
                <li key={`${source.fileName}-${source.page}-${index}`}>
                  {source.fileName}, page {source.page} —
                  similarity {source.similarity.toFixed(3)}
                </li>
              ))}
            </ul>
          )}

          <h3>MCP pattern results</h3>
          <p className="preserve-lines">{result.patternResults}</p>
        </section>
      )}
    </main>
  );
}