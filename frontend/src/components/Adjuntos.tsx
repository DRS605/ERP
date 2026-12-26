import { useEffect, useRef, useState, type DragEvent } from "react";
import { api } from "../lib/cliente";
import { fechaHora } from "../lib/format";
import { Confirmacion } from "./BajaTercero";

export interface FicheroAdjunto { id: string; nombre: string; tipo: string; tamano: number; usuario: string; creadoEn: string }

const tamano = (bytes: number) => (bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))}\u00a0KB` : `${(bytes / 1024 / 1024).toLocaleString("es-ES", { maximumFractionDigits: 1 })} MB`);

interface Props {
  adjuntos: FicheroAdjunto[];
  puede: boolean;
  /** Los tipos de fichero que se admiten, como los entiende el navegador. */
  tipos: string;
  textoAnadir: string;
  /** De qué son: «Fotos y documentos». */
  nombre: string;
  vacio: string;
  ruta: (id: string) => string;
  subir: (fichero: File) => Promise<void>;
  quitar: (id: string) => Promise<void>;
}

/** Los ficheros adjuntos de un documento: se suben en cuanto se eligen o se arrastran, y se abren al pulsarlos. */
export function Adjuntos({ adjuntos, puede, tipos, textoAnadir, nombre, vacio, ruta, subir: subirUno, quitar }: Props) {
  const entrada = useRef<HTMLInputElement>(null);
  const [subiendo, setSubiendo] = useState("");
  const [errores, setErrores] = useState<string[]>([]);
  const [encima, setEncima] = useState(false);
  const [quitando, setQuitando] = useState<FicheroAdjunto | null>(null);

  async function subir(ficheros: File[]) {
    if (ficheros.length === 0 || subiendo) return;
    const mal: string[] = [];
    for (const [i, f] of ficheros.entries()) {
      setSubiendo(ficheros.length === 1 ? "Subiendo…" : `Subiendo ${i + 1} de ${ficheros.length}…`);
      try {
        await subirUno(f);
      } catch (e) {
        mal.push(e instanceof Error ? e.message : `No se pudo subir «${f.name}».`);
      }
    }
    setErrores([...new Set(mal)]);
    setSubiendo("");
    if (entrada.current) entrada.current.value = "";
  }
  const soltar = (e: DragEvent) => {
    e.preventDefault();
    setEncima(false);
    void subir([...e.dataTransfer.files]);
  };

  return (
    <div className={`adjuntos${encima ? " encima" : ""}`} onDragOver={puede ? (e) => { e.preventDefault(); setEncima(true); } : undefined} onDragLeave={() => setEncima(false)} onDrop={puede ? soltar : undefined}>
      {puede && (
        <p>
          <input ref={entrada} type="file" multiple accept={tipos} hidden aria-label={`Seleccionar ${nombre.toLowerCase()}`} onChange={(e) => void subir([...(e.target.files ?? [])])} />
          <button type="button" className="btn small secondary" disabled={!!subiendo} onClick={() => entrada.current?.click()}>{subiendo || textoAnadir}</button>
        </p>
      )}
      {errores.map((e) => <p key={e} className="aviso error" role="alert">{e}</p>)}
      {adjuntos.length === 0 ? <p className="vacio-ficha">{vacio}</p> : (
        <ul className="galeria-adjuntos" aria-label={nombre}>
          {adjuntos.map((a) => <Adjunto key={a.id} adjunto={a} ruta={ruta(a.id)} onQuitar={puede ? () => setQuitando(a) : undefined} />)}
        </ul>
      )}
      {quitando && (
        <Confirmacion titulo={`Eliminar «${quitando.nombre}»`} textoAceptar="Quitar" peligro onCancelar={() => setQuitando(null)} onAceptar={async () => { await quitar(quitando.id); setQuitando(null); }}>
          El archivo se elimina definitivamente.
        </Confirmacion>
      )}
    </div>
  );
}

/** Con qué tipo se abre en el navegador un fichero de un tercero. Un XML, como texto: como página podría ejecutar lo que llevara dentro. */
export const tipoParaAbrir = (tipo: string) => (tipo === "application/pdf" || /^image\/(png|jpeg|webp)$/.test(tipo) ? tipo : "text/plain;charset=utf-8");
const siglas = (a: FicheroAdjunto) => (a.tipo === "application/pdf" ? "PDF" : a.tipo.startsWith("image/") ? "" : "XML");

function Adjunto({ adjunto: a, ruta, onQuitar }: { adjunto: FicheroAdjunto; ruta: string; onQuitar?: () => void }) {
  const [url, setUrl] = useState<string | null>(null);
  const [falla, setFalla] = useState(false);
  useEffect(() => {
    let creada: string | null = null;
    let vigente = true;
    api.archivo(ruta).then((b) => {
      if (!vigente) return;
      creada = URL.createObjectURL(new Blob([b], { type: tipoParaAbrir(a.tipo) }));
      setUrl(creada);
    }).catch(() => vigente && setFalla(true));
    return () => { vigente = false; if (creada) URL.revokeObjectURL(creada); };
  }, [ruta, a.tipo]);
  return (
    <li>
      <a href={url ?? undefined} target="_blank" rel="noreferrer" className="miniatura" aria-label={`Abrir ${a.nombre}`}>
        {falla ? <span>No se pudo leer</span> : siglas(a) ? <span className="es-pdf">{siglas(a)}</span> : url ? <img src={url} alt={a.nombre} /> : <span>Cargando…</span>}
      </a>
      <strong title={a.nombre}>{a.nombre}</strong>
      <span className="dato-menor">{a.usuario}, {fechaHora(a.creadoEn)} · {tamano(a.tamano)}</span>
      {onQuitar && <button type="button" className="enlace" aria-label={`Quitar ${a.nombre}`} onClick={onQuitar}>Quitar</button>}
    </li>
  );
}

/** Los ficheros de un documento que aún no se ha guardado: se suben al registrarlo. */
export function AdjuntosPorSubir({ ficheros, tipos, textoAnadir, onCambio }: { ficheros: File[]; tipos: string; textoAnadir: string; onCambio: (ficheros: File[]) => void }) {
  const entrada = useRef<HTMLInputElement>(null);
  const anadir = (nuevos: File[]) => {
    onCambio([...ficheros, ...nuevos.filter((n) => !ficheros.some((f) => f.name === n.name && f.size === n.size))]);
    if (entrada.current) entrada.current.value = "";
  };
  return (
    <div className="adjuntos" onDragOver={(e) => e.preventDefault()} onDrop={(e) => { e.preventDefault(); anadir([...e.dataTransfer.files]); }}>
      <p>
        <input ref={entrada} type="file" multiple accept={tipos} hidden aria-label="Seleccionar documentos" onChange={(e) => anadir([...(e.target.files ?? [])])} />
        <button type="button" className="btn small secondary" onClick={() => entrada.current?.click()}>{textoAnadir}</button>
      </p>
      {ficheros.length === 0 ? <p className="vacio-ficha">Sin documentos.</p> : (
        <ul className="ficheros-por-subir" aria-label="Documentos por subir">
          {ficheros.map((f, i) => (
            <li key={`${f.name}${f.size}`}><strong>{f.name}</strong> <span className="dato-menor">{tamano(f.size)}</span> <button type="button" className="enlace" aria-label={`Quitar ${f.name}`} onClick={() => onCambio(ficheros.filter((_, j) => j !== i))}>Quitar</button></li>
          ))}
        </ul>
      )}
    </div>
  );
}
