import { useEffect, useId, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { camposPara, porGrupos, useContextoDiseno } from "../lib/contextoDiseno";
import { insertar } from "../lib/insertarFormula";
import { normalizar } from "../lib/tabla";
import { Modal } from "./Modal";

interface PropsCampo {
  etiqueta: string;
  id: string;
  valor: string | null | undefined;
  /** Null: vacío. */
  onCambio: (valor: string | null) => void;
  /** De qué tabla es: sus filas también dan campos. */
  tabla?: string | null;
  /** Se cumple o no: sin llaves. */
  esCondicion?: boolean;
  /** Más de una: un texto largo. */
  lineas?: number;
  ancho?: 2 | 3 | 4 | 6;
}

/** Un texto con campos y fórmulas: se escribe directamente o con el editor. */
export function CampoFormula({ etiqueta, id, valor, onCambio, tabla = null, esCondicion = false, lineas = 1, ancho = 6 }: PropsCampo) {
  const { soloLectura } = useContextoDiseno();
  const [abierto, setAbierto] = useState(false);
  const comun = { id, value: valor ?? "", disabled: soloLectura, spellCheck: false, onChange: (e: { target: { value: string } }) => onCambio(e.target.value || null) };
  return (
    <div className={`campo ancho-${ancho} campo-formula`}>
      <label htmlFor={id}>{etiqueta}</label>
      <div className="campo-con-boton">
        {lineas > 1 ? <textarea rows={lineas} {...comun} /> : <input className={esCondicion ? "mono" : undefined} {...comun} />}
        {!soloLectura && <button type="button" className="btn small secondary boton-formula" aria-label={`Editor de fórmulas: ${etiqueta}`} title="Campos y fórmulas" onClick={() => setAbierto(true)}>fx</button>}
      </div>
      {abierto && <EditorFormula titulo={etiqueta} inicial={valor ?? ""} tabla={tabla} esCondicion={esCondicion} onCerrar={() => setAbierto(false)} onAceptar={(v) => { onCambio(v.trim() ? v : null); setAbierto(false); }} />}
    </div>
  );
}

interface Prueba { error: string | null; valores: string[] }

/** El editor: el texto, los campos y las funciones que se pueden poner, y el resultado con el documento de muestra. */
export function EditorFormula({ titulo, inicial, tabla, esCondicion, onCerrar, onAceptar }: { titulo: string; inicial: string; tabla: string | null; esCondicion: boolean; onCerrar: () => void; onAceptar: (texto: string) => void }) {
  const { definicion, muestra, traducciones } = useContextoDiseno();
  const [texto, setTexto] = useState(inicial);
  const [lista, setLista] = useState<"campos" | "funciones">("campos");
  const [filtro, setFiltro] = useState("");
  const [prueba, setPrueba] = useState<Prueba | null>(null);
  const zona = useRef<HTMLTextAreaElement>(null);
  const base = useId();
  const pedida = useRef(0);

  useEffect(() => {
    const n = ++pedida.current;
    if (!texto.trim()) {
      setPrueba(null);
      return;
    }
    const espera = setTimeout(() => {
      api.post<Prueba>("/disenos-impresos/formula", { tipo: definicion.tipo, texto, esCondicion, tabla, documentoId: muestra.documentoId, idioma: muestra.idioma || null, contenido: { traducciones } })
        .then((r) => { if (n === pedida.current) setPrueba(r); })
        .catch((e: Error) => { if (n === pedida.current) setPrueba({ error: e.message, valores: [] }); });
    }, 250);
    return () => clearTimeout(espera);
  }, [texto, esCondicion, tabla, definicion.tipo, muestra.documentoId, muestra.idioma, traducciones]);

  function poner(que: string, dentro = 0) {
    const t = zona.current;
    const [desde, hasta] = t ? [t.selectionStart, t.selectionEnd] : [texto.length, texto.length];
    const nuevo = insertar(texto, desde, hasta, que, esCondicion, dentro);
    setTexto(nuevo.texto);
    requestAnimationFrame(() => { zona.current?.focus(); zona.current?.setSelectionRange(nuevo.cursor, nuevo.cursor); });
  }

  const busca = normalizar(filtro);
  const vale = (...que: string[]) => !busca || que.some((q) => normalizar(q).includes(busca));
  const campos = porGrupos(camposPara(definicion, tabla).filter((c) => vale(c.campo.nombre, c.campo.clave, c.grupo)), (c) => c.grupo);
  const funciones = porGrupos(definicion.funciones.filter((f) => vale(f.nombre, f.descripcion, f.grupo)), (f) => f.grupo);

  return (
    <Modal titulo={titulo} ancho={900} textoGuardar="Aceptar" onCerrar={onCerrar} onGuardar={() => onAceptar(texto)}>
      <div className="editor-formula">
        <div className="formula-escrita">
          <label htmlFor={`${base}-texto`}>{esCondicion ? "Condición" : "Texto"}</label>
          <textarea ref={zona} id={`${base}-texto`} className="mono" rows={7} spellCheck={false} autoFocus value={texto} onChange={(e) => setTexto(e.target.value)} />
          <div className="resultado-formula" aria-live="polite">
            {prueba?.error ? <p className="ayuda-error" role="alert">{prueba.error}</p>
              : prueba && (
                <>
                  <span className="etiqueta-grupo">{tabla && prueba.valores.length > 1 ? "Resultado de las primeras filas" : "Resultado"}</span>
                  <ul>{prueba.valores.map((v, i) => <li key={i}>{v.trim() ? v : <span className="muted">Vacío</span>}</li>)}</ul>
                </>
              )}
          </div>
        </div>
        <div className="lista-formula">
          <div className="segmentado" role="group" aria-label="Contenido disponible">
            <button type="button" className={lista === "campos" ? "activo" : undefined} aria-pressed={lista === "campos"} onClick={() => setLista("campos")}>Campos</button>
            <button type="button" className={lista === "funciones" ? "activo" : undefined} aria-pressed={lista === "funciones"} onClick={() => setLista("funciones")}>Funciones</button>
          </div>
          <input type="search" aria-label={lista === "campos" ? "Buscar un campo" : "Buscar una función"} placeholder="Buscar" value={filtro} onChange={(e) => setFiltro(e.target.value)} />
          <div className="opciones-formula">
            {lista === "campos" ? campos.map(([grupo, suyos]) => (
              <section key={grupo} aria-label={grupo}>
                <h4>{grupo}</h4>
                {suyos.map((c) => (
                  <button key={c.campo.clave} type="button" onClick={() => poner(c.campo.clave)}><span>{c.campo.nombre}</span><span className="dato-menor mono">{c.campo.clave}</span></button>
                ))}
              </section>
            )) : funciones.map(([grupo, suyas]) => (
              <section key={grupo} aria-label={grupo}>
                <h4>{grupo}</h4>
                {suyas.map((f) => (
                  <button key={f.nombre} type="button" onClick={() => poner(`${f.nombre}()`, 1)}>
                    <span className="mono">{f.sintaxis}</span><span className="dato-menor">{f.descripcion}</span><span className="dato-menor mono">{f.ejemplo}</span>
                  </button>
                ))}
              </section>
            ))}
            {(lista === "campos" ? campos : funciones).length === 0 && <p className="vacio-ficha">Sin resultados.</p>}
          </div>
        </div>
      </div>
    </Modal>
  );
}
