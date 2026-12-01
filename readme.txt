1.	React UI → API: The user selects PDFs. The proposed React code sends each file to POST /api/documents.
2.	API → Blob Storage: For each request, the API validates the PDF, creates a job ID, and uploads the file to Blob Storage as {jobId}.pdf. It sets the blob’s status to queued.
3.	API → Service Bus: After the blob upload succeeds, the API sends a message containing the job ID, not the PDF, to the queue. It returns 202 Accepted and the job ID to the UI.
4.	Service Bus → worker: The background worker receives and locks a message. Using the job ID, it finds the PDF in Blob Storage and marks it processing.
5.	Worker → indexing: The worker downloads the PDF to a temporary file and calls PdfSemanticIndex.IndexAsync. That method extracts text, creates chunks and embeddings, and saves them in PostgreSQL.
6.	Worker → completion: The worker marks the blob completed, completes the queue message, and deletes the temporary file. On an indexing error, the proposed worker logs it, marks the blob failed, and dead-letters the message.
7.	UI → status API: The UI polls for each job’s status and displays the result.
8.
