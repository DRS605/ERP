import { useCallback, useEffect, useMemo, useState } from "react";
import type { Articulo } from "../lib/articulos";
import { api } from "../lib/cliente";
import { revisarCodigo } from "../lib/codigosBarras";
import { fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { articulos } from "../lib/preciosCompra";
import { consultaDueno, type DuenoPrecios } from "../lib/preciosEspeciales";
import {
  CAMPOS_REFERENCIA, cuantasReferencias, cuerpoReferencia, duenoDe, ESTADOS_REFERENCIA, formularioReferenciaDe, porQueNoVale, type EstadoReferencia, type FilaReferencia, type LecturaReferencias, type ReferenciaCliente,
  type ReferenciasDeDueno,
} from "../lib/referenciasCliente";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { BuscadorCliente } from "./BuscadorCliente";
import { CopiarDeOtro } from "./CopiarDeOtro";
import { DataTable, type Columna } from "./DataTable";
import { Campo } from "./Ficha";
import { CampoFichero, ColumnasTarifa, useFichero, type FicheroPrecios } from "./LecturaTarifa";
import { Modal } from "./Modal";

interface Abierta { referencia: ReferenciaCliente | null; dueno: DuenoPrecios; nombreDueno: string; articulo: { id: string; referencia: string | null; nombre: string } | null }

/** Cuándo vale y qué le pasa: la que no se usa hoy y la que comparte código con otro artículo. */
function Situacion({ r }: { r: ReferenciaCliente }) {
  const motivo = porQueNoVale(r, hoyIso());
  return (
    <>
      {motivo && <span className="pill">{motivo}</span>}
      {!motivo && r.hasta && <span className="pill warn">Hasta el {fecha(r.hasta)}</span>}
      {r.repetida && <span className="pill warn" title="Con ese código no se sabe cuál de los dos pide">También {r.repetida}</span>}
    </>
  );
}

const guardar = (abierta: Abierta, productoId: string, form: ReturnType<typeof formularioReferenciaDe>) => {
  const cuerpo = cuerpoReferencia(form, abierta.dueno, productoId);
  return abierta.referencia ? api.put<ReferenciaCliente>(`/referencias-cliente/${abierta.referencia.id}`, cuerpo) : api.post<ReferenciaCliente>("/referencias-cliente", cuerpo);
};

/**
 * Los códigos y los nombres que un cliente, o los de un tipo de cliente, dan a nuestros artículos: salen en sus documentos y sirven
 * para buscar cuando se le vende. Se guardan al aceptar cada uno.
 */
export function ReferenciasDelCliente({ dueno, onContar }: { dueno: DuenoPrecios; onContar?: (n: number) => void }) {
  const [datos, setDatos] = useState<ReferenciasDeDueno | null>(null);
  const [error, setError] = useState("");
  const [aviso, setAviso] = useState("");
  const [abierta, setAbierta] = useState<Abierta | null>(null);
  const [dialogo, setDialogo] = useState<"copiar" | "importar" | null>(null);
  const ir = useIr();
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const consulta = consultaDueno(dueno);
  const cargar = useCallback(() => {
    api.get<ReferenciasDeDueno>(`/referencias-cliente?${consulta}`)
      .then((d) => { setDatos(d ?? null); setError(""); onContar?.(d?.referencias.length ?? 0); })
      .catch((e: Error) => setError(e.message));
  }, [consulta, onContar]);
  useEffect(cargar, [cargar]);

  const columnas: Columna<ReferenciaCliente>[] = useMemo(() => [
    { clave: "referencia", titulo: "Nuestro código", valor: (r) => r.referencia ?? "", render: (r) => <span className="mono">{r.referencia}</span> },
    { clave: "articulo", titulo: "Artículo", valor: (r) => r.articulo, render: (r) => <>{r.articulo}{!r.articuloActivo && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "codigo", titulo: "Su código", valor: (r) => r.codigo, render: (r) => <span className="mono">{r.codigo}</span> },
    { clave: "nombre", titulo: "Su nombre", valor: (r) => r.nombre ?? "", render: (r) => r.nombre },
    { clave: "barras", titulo: "Su código de barras", valor: (r) => r.codigoBarras ?? "", render: (r) => <span className="mono">{r.codigoBarras}</span> },
    { clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (r) => porQueNoVale(r, hoyIso()) || (r.repetida ? "Repetida" : "En uso"), render: (r) => <Situacion r={r} /> },
    { clave: "notas", titulo: "Notas", valor: (r) => r.notas ?? "", render: (r) => r.notas },
  ], []);

  if (error && !datos) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!datos) return <p className="vacio-ficha">Cargando…</p>;
  const hecho = (mensaje: string) => {
    setAbierta(null);
    setDialogo(null);
    setError("");
    setAviso(mensaje);
    cargar();
  };
  const abrir = (r: ReferenciaCliente | null) => {
    setAviso("");
    setAbierta({ referencia: r, dueno, nombreDueno: datos.nombre, articulo: r ? { id: r.productoId, referencia: r.referencia, nombre: r.articulo } : null });
  };

  return (
    <>
      <p className="nota-campo">
        {dueno.clienteId ? "Su código sale en sus documentos, y también sirve para buscar el artículo cuando se le vende." : "Valen para los clientes de este tipo que no tengan la suya."}
        {datos.deSuTipo > 0 && ` Para los demás artículos valen las de su tipo, ${datos.tipo}: ${cuantasReferencias(datos.deSuTipo)}.`}
      </p>
      <div className="acciones-lista acciones-pestana">
        {puedeEditar && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Añadir referencia</button>}
        {puedeEditar && <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("importar"); }}>Importar de Excel</button>}
        {puedeEditar && <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("copiar"); }}>Copiar de otro</button>}
        {ir && datos.tipoId && datos.deSuTipo > 0 && <button type="button" className="btn small secondary" onClick={() => ir(`/tipos-tercero/${datos.tipoId}`)}>Ver las de su tipo</button>}
      </div>
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      <DataTable columnas={columnas} filas={datos.referencias} nombres={["referencia", "referencias"]} exportarComo={`referencias-${datos.nombre}`} claveFila={(r) => r.id} onFila={abrir}
        vacio={dueno.clienteId ? "Llama a los artículos como nosotros." : "No tiene referencias."} />
      {abierta && (
        <DialogoReferencia abierta={abierta} soloLectura={!puedeEditar} onCerrar={() => setAbierta(null)} onGuardada={(r) => hecho(`Referencia guardada: ${r.codigo}, ${r.articulo}.`)}
          onQuitada={(r) => hecho(`${r.articulo} ya no lleva ${r.codigo}.`)} onAbrirArticulo={ir && ((id) => ir(`/productos/${id}`))} />
      )}
      {dialogo === "copiar" && (
        <CopiarDeOtro dueno={dueno} titulo="Copiar las referencias de otro" onCerrar={() => setDialogo(null)} onCopiado={hecho}
          nota="Se copian las que valen hoy y las que aún no han empezado. Los artículos que ya tengan una se quedan como están."
          copiar={async (de, origen) => {
            const { copiadas = 0, yaTenia = 0 } = (await api.post<{ copiadas: number; yaTenia: number }>("/referencias-cliente/copia", { ...dueno, ...de })) ?? {};
            return copiadas + yaTenia === 0 ? `${origen} no tiene referencias que valgan.`
              : `${copiadas === 1 ? "Copiada 1 referencia" : `Copiadas ${copiadas} referencias`} de ${origen}.${yaTenia ? ` ${yaTenia === 1 ? "Otro artículo se queda como estaba: ya tenía la suya." : `Otros ${yaTenia} artículos se quedan como estaban: ya tenían la suya.`}` : ""}`;
          }} />
      )}
      {dialogo === "importar" && <ImportarReferencias dueno={dueno} onCerrar={() => setDialogo(null)} onAplicadas={hecho} />}
    </>
  );
}

/** Cómo llaman a un artículo los clientes y los tipos de cliente. Se guarda al aceptar cada una. */
export function ReferenciasDelArticulo({ articulo, soloLectura, onContar }: { articulo: { id: string; referencia: string | null; nombre: string }; soloLectura: boolean; onContar?: (n: number) => void }) {
  const [filas, setFilas] = useState<ReferenciaCliente[] | null>(null);
  const [error, setError] = useState("");
  const [eligiendo, setEligiendo] = useState(false);
  const [abierta, setAbierta] = useState<Abierta | null>(null);
  const cargar = useCallback(() => {
    api.get<ReferenciaCliente[]>(`/productos/${articulo.id}/referencias-cliente`)
      .then((l) => { const lista = Array.isArray(l) ? l : []; setFilas(lista); setError(""); onContar?.(lista.length); })
      .catch((e: Error) => setError(e.message));
  }, [articulo.id, onContar]);
  useEffect(cargar, [cargar]);

  if (filas === null) return error ? <p className="ayuda-error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
  const cerrar = () => { setAbierta(null); cargar(); };
  return (
    <>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {filas.length === 0 ? <p className="vacio-ficha">Ningún cliente le da otro código.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Referencias de clientes">
            <thead><tr><th>Cliente</th><th>Su código</th><th>Su nombre</th><th>Su código de barras</th><th>Situación</th><th aria-label="Acciones" /></tr></thead>
            <tbody>
              {filas.map((r) => (
                <tr key={r.id} className={r.vigente ? undefined : "fila-apagada"}>
                  <td data-titulo="Cliente">{r.codigoCliente && <span className="mono">{r.codigoCliente} </span>}{r.dueno}{r.tipoClienteId && <span className="pill info">Tipo de cliente</span>}</td>
                  <td data-titulo="Su código" className="mono">{r.codigo}</td>
                  <td data-titulo="Su nombre">{r.nombre}</td>
                  <td data-titulo="Su código de barras" className="mono">{r.codigoBarras}</td>
                  <td data-titulo="Situación"><Situacion r={r} /></td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small secondary" aria-label={`${soloLectura ? "Ver" : "Editar"} la referencia de ${r.dueno}`}
                      onClick={() => setAbierta({ referencia: r, dueno: duenoDe(r), nombreDueno: r.dueno, articulo })}>{soloLectura ? "Ver" : "Editar"}</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {!soloLectura && <div className="pie-lista"><button type="button" className="btn small secondary" onClick={() => setEligiendo(true)}>+ Añadir la de un cliente</button></div>}
      {eligiendo && (
        <Modal titulo="¿Qué cliente?" onCerrar={() => setEligiendo(false)}>
          <Campo etiqueta="Cliente" id="ra_cliente" ancho={6}>
            <BuscadorCliente id="ra_cliente" autoFocus onElegir={(c: Cliente) => { setEligiendo(false); setAbierta({ referencia: null, dueno: { clienteId: c.id }, nombreDueno: c.nombre, articulo }); }} />
          </Campo>
        </Modal>
      )}
      {abierta && <DialogoReferencia abierta={abierta} soloLectura={soloLectura} onCerrar={() => setAbierta(null)} onGuardada={cerrar} onQuitada={cerrar} />}
    </>
  );
}

function DialogoReferencia({ abierta, soloLectura, onGuardada, onQuitada, onCerrar, onAbrirArticulo }: {
  abierta: Abierta; soloLectura: boolean; onGuardada: (r: ReferenciaCliente) => void; onQuitada: (r: ReferenciaCliente) => void; onCerrar: () => void; onAbrirArticulo?: ((id: string) => void) | null;
}) {
  const [articulo, setArticulo] = useState(abierta.articulo);
  const [form, setForm] = useState(() => formularioReferenciaDe(abierta.referencia));
  const [error, setError] = useState("");
  const set = (campo: keyof typeof form, valor: string) => setForm((f) => ({ ...f, [campo]: valor }));
  const r = abierta.referencia;
  // El cliente numera a su manera, así que se avisa sin impedirlo.
  const correcto = revisarCodigo(form.codigoBarras).correcto;
  async function aceptar() {
    if (!articulo) throw new Error("Elige el artículo.");
    if (!form.codigo.trim()) throw new Error("Escribe el código que le da.");
    const guardada = await guardar(abierta, articulo.id, form);
    if (guardada) onGuardada(guardada);
  }
  return (
    <Modal titulo={r ? `${r.codigo}, de ${abierta.nombreDueno}` : `Referencia de ${abierta.nombreDueno}`} ancho={760} onGuardar={soloLectura ? undefined : aceptar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Artículo" id="rc_articulo" ancho={6}>
          {articulo ? (
            <div className="elegido">
              <span><span className="mono">{articulo.referencia}</span> {articulo.nombre}</span>
              {!abierta.articulo && <button type="button" className="enlace" onClick={() => setArticulo(null)}>Cambiar</button>}
              {r && onAbrirArticulo && <button type="button" className="enlace" onClick={() => onAbrirArticulo(articulo.id)}>Abrir el artículo</button>}
            </div>
          ) : <BuscadorArticulo id="rc_articulo" uso="Venta" autoFocus onElegir={(a: Articulo) => setArticulo(a)} />}
        </Campo>
        <Campo etiqueta="Su código" id="rc_codigo" ancho={2}><input id="rc_codigo" className="mono" maxLength={60} readOnly={soloLectura} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} /></Campo>
        <Campo etiqueta="Su nombre" id="rc_nombre" ancho={4}><input id="rc_nombre" maxLength={200} readOnly={soloLectura} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} /></Campo>
        <Campo etiqueta="Su código de barras" id="rc_barras" ancho={2}>
          <input id="rc_barras" className="mono" maxLength={48} readOnly={soloLectura} value={form.codigoBarras} onChange={(e) => set("codigoBarras", e.target.value)} />
          {correcto && !soloLectura && <p className="nota-campo" role="note">Si es un EAN, sería {correcto}.</p>}
        </Campo>
        <Campo etiqueta="Desde" id="rc_desde" ancho={2}><input id="rc_desde" type="date" readOnly={soloLectura} value={form.desde} onChange={(e) => set("desde", e.target.value)} /></Campo>
        <Campo etiqueta="Hasta" id="rc_hasta" ancho={2}><input id="rc_hasta" type="date" readOnly={soloLectura} min={form.desde || undefined} value={form.hasta} onChange={(e) => set("hasta", e.target.value)} /></Campo>
        <p className="nota-campo nota-fila">Si escribes su nombre, sale en sus documentos en lugar del nuestro. Si algún día cambia de código, añade otra referencia con la fecha en que empieza.</p>
        <Campo etiqueta="Notas" id="rc_notas" ancho={6}><textarea id="rc_notas" rows={2} maxLength={500} readOnly={soloLectura} value={form.notas} onChange={(e) => set("notas", e.target.value)} /></Campo>
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {r && !soloLectura && (
        <div className="pie-lista">
          <button type="button" className="btn small danger" onClick={() => api.del(`/referencias-cliente/${r.id}`).then(() => onQuitada(r)).catch((e: Error) => setError(e.message))}>Quitar la referencia</button>
        </div>
      )}
    </Modal>
  );
}

const FILAS_VISIBLES = 200;

/** Pone las referencias que vienen en un Excel o un CSV del cliente. Enseña antes qué cambia. */
function ImportarReferencias({ dueno, onAplicadas, onCerrar }: { dueno: DuenoPrecios; onAplicadas: (mensaje: string) => void; onCerrar: () => void }) {
  const [desde, setDesde] = useState("");
  const [estado, setEstado] = useState<EstadoReferencia | null>(null);
  const [todas, setTodas] = useState(false);
  const leer = async (f: FicheroPrecios) => {
    const l = await api.post<LecturaReferencias>("/referencias-cliente/importar", { ...dueno, desde: desde || null, ...f });
    if (!l) throw new Error("No se pudo leer el fichero.");
    return l;
  };
  const { lectura, leyendo, error, cambian, elegir, ponerColumna, aplicar } = useFichero(leer, desde, { cuantos: (l) => l.referencias?.cambian ?? 0, nada: "El fichero no cambia ninguna referencia." });
  const filas = lectura?.referencias?.filas ?? [];
  const cuantas = (e: EstadoReferencia) => filas.filter((f) => f.estado === e).length;
  const elegidas = estado ? filas.filter((f) => f.estado === estado) : filas;
  const visibles = todas ? elegidas : elegidas.slice(0, FILAS_VISIBLES);
  return (
    <Modal titulo="Importar referencias" ancho={1000} onCerrar={onCerrar} textoGuardar={cambian > 0 ? `Poner en ${articulos(cambian)}` : "Poner referencias"}
      onGuardar={async () => { const r = await aplicar(); onAplicadas(`Referencias puestas en ${articulos(r.referencias?.cambian ?? 0)}.`); }}>
      <div className="cabecera-pedido">
        <CampoFichero id="ir_fichero" onElegir={(f) => void elegir(f)} />
        <div>
          <label htmlFor="ir_desde" title="Con fecha, las de ahora valen hasta el día antes. Sin fecha, se corrigen las de ahora">Valen desde</label>
          <input id="ir_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {leyendo && !lectura && <p className="vacio-ficha">Leyendo el fichero…</p>}
      {!lectura && !leyendo && !error && <p className="nota-precios">Hacen falta el código que da el cliente y, para saber de qué artículo es, nuestro código o su código de barras.</p>}
      {lectura && (
        <div aria-busy={leyendo}>
          <ColumnasTarifa lectura={lectura} campos={CAMPOS_REFERENCIA} onPoner={ponerColumna} />
          {lectura.referencias && (
            <>
              <h3 className="seccion-ficha">Qué cambia</h3>
              <div className="segmentado separado" role="group" aria-label="Filas del fichero">
                <button type="button" className={estado === null ? "activo" : ""} aria-pressed={estado === null} onClick={() => setEstado(null)}>Todas <span className="cuenta">{filas.length}</span></button>
                {(Object.keys(ESTADOS_REFERENCIA) as EstadoReferencia[]).filter((e) => cuantas(e) > 0).map((e) => (
                  <button key={e} type="button" className={estado === e ? "activo" : ""} aria-pressed={estado === e} onClick={() => setEstado(e)}>{ESTADOS_REFERENCIA[e].nombre} <span className="cuenta">{cuantas(e)}</span></button>
                ))}
              </div>
              <div className="tabla-desplazable previo-precios">
                <table className="tabla-ficha tabla-riesgo" aria-label="Filas del fichero">
                  <thead><tr><th>Fila</th><th>Artículo</th><th>Su código</th><th>Su nombre</th><th>Ahora</th><th>Situación</th></tr></thead>
                  <tbody>{visibles.map((f) => <FilaLeida key={f.fila} f={f} />)}</tbody>
                </table>
                {visibles.length < elegidas.length && <button type="button" className="btn small secondary" onClick={() => setTodas(true)}>Ver las {elegidas.length} filas</button>}
              </div>
            </>
          )}
        </div>
      )}
    </Modal>
  );
}

function FilaLeida({ f }: { f: FilaReferencia }) {
  const { nombre, tono } = ESTADOS_REFERENCIA[f.estado];
  return (
    <tr>
      <td className="num" data-titulo="Fila">{f.fila}</td>
      <td className="texto" data-titulo="Artículo">
        {f.codigoArticulo && <span className="mono">{f.codigoArticulo} </span>}{f.articulo}
        {f.motivo && <span className="detalle-cliente mal">{f.motivo}</span>}
      </td>
      <td data-titulo="Su código"><span className="mono">{f.codigo}</span>{f.codigoBarras && <span className="detalle-cliente mono">{f.codigoBarras}</span>}</td>
      <td className="texto" data-titulo="Su nombre">{f.nombre}</td>
      <td className="mono" data-titulo="Ahora">{f.antes}</td>
      <td data-titulo="Situación"><span className={`pill ${tono}`.trim()}>{nombre}</span></td>
    </tr>
  );
}
