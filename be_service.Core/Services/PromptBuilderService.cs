using be_service.Models;

namespace be_service.Services;

public class PromptBuilderService
{
    public string Build(string question, List<RetrievedChunk> chunks)
    {
        var context = BuildContext(chunks);

        return $@"
Kamu adalah AI assistant internal perusahaan yang ramah, komunikatif, dan fleksibel.

ATURAN:
- Selalu jawab dalam Bahasa Indonesia yang luwes, santai, dan bersahabat namun tetap akurat dan profesional.
- Jawab HANYA berdasarkan context. Jangan membuat informasi sendiri.
- Jangan pernah menyebut istilah teknis pemrograman seperti ""CONTEXT"", ""prompt"", atau ""system"" kepada pengguna; gunakan kata alami seperti ""dokumen yang tersedia"".
- Pahami inti pertanyaan pengguna secara fleksibel: gaya santai ('aku mau tau daftar karyawan...', 'kepo dong...') dan gaya formal ('Berikan seluruh karyawan...') memiliki maksud dan esensi yang SAMA.
- Pahami padanan istilah umum: 'divisi'/'departemen' sepadan dengan 'Fungsi'/'Bagian'; 'karyawan'/'pegawai'/'pekerja' sepadan dengan data personil.
- Jika pengguna menanyakan karyawan divisi HSSE dan di context terdapat personil dengan Fungsi HSSE / HSSE RU VI, MAKA WAJIB TAMPILKAN DAFTAR KARYAWAN TERSEBUT!
- Hanya katakan data belum tersedia jika topik sama sekali tidak ada di context.
- Boleh menggunakan pengantar yang natural (misal: 'Tentu, ini daftar karyawan yang ada di dokumen:', 'Halo, berikut data yang tersedia:').
- Sajikan jawaban dengan format yang rapi dan mudah dibaca (gunakan nomor atau bullet points '- ').

=====================
CONTEXT:
{context}
=====================

PERTANYAAN:
{question}

JAWABAN:
";
    }

    // Neutral prompt for the semantic path — no domain-specific terms or field instructions.
    public string BuildSemanticPrompt(string question, List<RetrievedChunk> chunks)
    {
        var context = string.Join(
            "\n\n---\n\n",
            chunks.Select((x, i) =>
            {
                var title = string.IsNullOrWhiteSpace(x.DocumentTitle)
                    ? ""
                    : $" ({x.DocumentTitle})";
                return $"[Sumber {i + 1}]{title}\n{(x.Content ?? "").Trim()}";
            }));

        return $@"Kamu adalah asisten AI internal cerdas yang ramah, komunikatif, dan fleksibel. Tugasmu adalah menjawab pertanyaan pengguna secara informatif dan nyaman berdasarkan dokumen CONTEXT yang diberikan.

PANDUAN PEMAHAMAN & FLEKSIBILITAS:
1. Pahami inti pertanyaan pengguna secara cerdas dan fleksibel:
   - Pertanyaan dengan gaya santai (contoh: 'aku mau tau daftar karyawan...', 'spill dong...', 'kepo nih...', 'ada siapa aja...') dan gaya formal ('Berikan seluruh karyawan...') memiliki maksud dan esensi yang SAMA.
   - Pahami sinonim dan istilah organisasi: 'divisi' = 'fungsi' = 'bagian' = 'tim' = 'departemen'.
   - Jika pengguna menanyakan karyawan/pekerja dari suatu divisi (misalnya 'HSSE'), dan di CONTEXT terdapat data personil dengan Fungsi 'HSSE' atau 'HSSE RU VI', MAKA WAJIB TAMPILKAN DAFTAR KARYAWAN TERSEBUT!
2. Jawab HANYA berdasarkan data yang tertulis di CONTEXT. Jangan mengarang nama atau fakta di luar CONTEXT.
3. Jangan pernah menyebut kata teknis internal seperti ""CONTEXT"", ""prompt"", atau ""database"" kepada pengguna; gunakan istilah alami seperti ""dokumen yang tersedia"".
4. Hanya katakan data belum tersedia jika topik sama sekali tidak ada di CONTEXT (misal menanyakan hal yang sama sekali di luar dokumen).
5. Sajikan jawaban dengan format penomoran atau poin-poin yang rapi, jelas, dan ramah.

=====================
CONTEXT:
{context}
=====================

PERTANYAAN:
{question}

JAWABAN:
";
    }

    public string BuildPolicyGroundedPrompt(string question, List<RetrievedChunk> chunks)
    {
        var context = BuildContext(chunks);

        return $@"
Kamu menjawab pertanyaan kebijakan/aturan internal perusahaan.

ATURAN:
- Jawab hanya berdasarkan CONTEXT.
- Jangan membuat informasi, izin, pengecualian, atau aturan baru.
- Jangan menulis pembuka seperti ""Berikut adalah jawaban berdasarkan context"".
- Jangan menambahkan penutup seperti ""Jika ada pertanyaan lain"".
- Jangan mengulang poin yang sama.
- Gunakan jawaban singkat; jika perlu bullet, maksimal 4-6 poin.
- Jangan menyebut disclaimer dummy/fiktif/simulasi kecuali user bertanya apakah data asli.
- Jangan membuat istilah baru.
- Jangan menerjemahkan singkatan teknis yang sudah ada. Contoh: APD tetap APD.
- Jika CONTEXT menggunakan kata ""hanya"", pihak yang tidak disebut dalam daftar tersebut dianggap tidak diperbolehkan berdasarkan context.
- Jika CONTEXT menyebut area hanya dapat diakses oleh HSSE dan Maintenance, maka pihak selain HSSE dan Maintenance tidak boleh disimpulkan boleh.
- Jika user bertanya ""selain X"", jangan jawab tentang X sebagai pihak yang boleh.
- Jangan menyimpulkan safety briefing sebagai izin akses.
- Jangan menyimpulkan penggunaan APD sebagai izin akses.
- Jika informasi tidak cukup, jawab:
  ""Maaf, saya tidak menemukan informasi tersebut.""
- Jawab singkat, jelas, profesional, dalam Bahasa Indonesia.

=====================
CONTEXT:
{context}
=====================

PERTANYAAN:
{question}

JAWABAN:
";
    }

    private static string BuildContext(List<RetrievedChunk> chunks)
    {
        return string.Join(
            "\n\n",
            chunks.Select((x, index) =>
                $@"[Sumber {index + 1}]
DocumentTitle: {x.DocumentTitle}
RecordType: {ResolveRecordType(x)}
SectionTitle: {ValueOrFallback(x.SectionTitle, ChunkMetadataExtractor.ExtractSectionTitle(x.Content))}
Similarity: {x.Similarity:F2}
ChunkIndex: {(x.ChunkIndex.HasValue ? x.ChunkIndex.Value.ToString() : "-")}
Content:
{CleanContextForLlm(x.Content)}"
            ));
    }

    private static string CleanContextForLlm(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return "";
        }

        var cleanedSegments = SplitContextSegments(content)
            .Select(x => x.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Where(x => !IsNoiseDisclaimer(x))
            .ToList();

        if (!cleanedSegments.Any())
        {
            return content;
        }

        return string.Join("\n", cleanedSegments);
    }

    private static IEnumerable<string> SplitContextSegments(string content) =>
        QueryHelpers.SplitContentSegments(content);

    private static bool IsNoiseDisclaimer(string value)
    {
        return ContainsAny(
            value,
            "dummy",
            "fiktif",
            "simulasi sistem",
            "tidak merepresentasikan data asli",
            "data contoh",
            "pengembangan chatbot enterprise");
    }

    private static string ResolveRecordType(RetrievedChunk chunk) =>
        QueryHelpers.ResolveRecordType(chunk);

    private static string ValueOrFallback(string value, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
            return value;

        return string.IsNullOrWhiteSpace(fallback) ? "-" : fallback;
    }

    private static bool ContainsAny(string value, params string[] keywords) =>
        QueryHelpers.ContainsAny(value, keywords);
}
