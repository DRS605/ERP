import { useCallback, useEffect, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { Buscador } from "../components/Buscador";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { CampoDisenoSerie, useDisenosAsignados } from "../components/DisenosAsignados";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { SelectorSerie } from "../components/SelectorSerie";
import { textoCentro, useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { cantidad, fecha } from "../lib/format";
import { anioActual } from "../lib/hoy";
import {
  ambitosDe, DOCUMENTOS_CON_SERIE, nombreDeDocumentos, numeroDeSerie, SIN_PREFIJO, textoSerie, useSeriesActivas,
  type AmbitoSerie, type AsignacionSerie, type EjercicioDeSerie, type FichaDeSerie, type Serie, type TipoConSerie,
} from "../lib/series";
import { sesion } from "../lib/sesion";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  /** Null: una nueva. */
  serie: Serie | null;
  pestana?: string;
  onCerrar: () => void;
  onGuardado: (mensaje: string) => void;
  /** Ha cambiado algo sin cerrar la ficha. */
  onCambio: () => void;
}

const inicioDe = (s: Serie | null, anio: number) => s?.inicios.find((i) => i.ejercicio === anio)?.primerNumero;
const formulario = (s: Serie | null, anio: number) => ({
  tipo: s?.tipoDocumento ?? ("Factura" as TipoConSerie), prefijo: s?.prefijo ?? "", nombre: s?.nombre ?? "", primero: String(inicioDe(s, anio) ?? (s?.reiniciaCadaAnio === false ? "" : 1)),
  reinicia: s?.reiniciaCadaAnio ?? true, seElige: s?.seElige ?? true, general: s?.general ?? false,
});

/** Ficha de una serie: qué numera, cómo van sus números y quién la usa. */
export function FichaSerie({ serie, pestana, onCerrar, onGuardado, onCambio }: Props) {
  const toast = useToast();
  const anio = serie?.ejercicio ?? anioActual();
  const [actual, setActual] = useState(serie);
  const [form, setForm] = useState(() => formulario(serie, anio));
  const [leida, setLeida] = useState<FichaDeSerie | null>(null);
  const [dialogo, setDialogo] = useState<"baja" | "eliminar" | "pasar" | null>(null);
  const gestiona = sesion.tienePermiso("empresa.ajustes");
  const set = <K extends keyof typeof form>(campo: K, valor: (typeof form)[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const id = serie?.id;
  const leer = useCallback(() => {
    if (!id) return;
    api.get<FichaDeSerie>(`/series/${id}`).then((f) => { if (f?.serie) { setLeida(f); setActual(f.serie); } }).catch((e: Error) => toast(e.message, "err"));
  }, [id, toast]);
  useEffect(leer, [leer]);
  const impresos = useDisenosAsignados("Serie", id);

  const numero = Number(form.primero) || 1;
  const proximo = actual && ((actual.documentos > 0) || (form.primero === formulario(actual, anio).primero && form.prefijo === actual.prefijo && form.tipo === actual.tipoDocumento)) ? actual.siguiente : numeroDeSerie(form.tipo, form.prefijo.trim(), anio, numero);

  async function guardar() {
    if (!form.prefijo.trim() && !SIN_PREFIJO.includes(form.tipo)) throw new ErrorFicha("Indica el prefijo, que distingue los números de cada serie.", "datos");
    if (form.primero.trim() && !(Number.isInteger(Number(form.primero)) && Number(form.primero) > 0)) throw new ErrorFicha("El primer número es un entero mayor que cero.", "datos");
    const datos = {
      tipoDocumento: form.tipo, prefijo: form.prefijo.trim(), nombre: form.nombre.trim() || null, reiniciaCadaAnio: form.reinicia, seElige: form.seElige, general: form.general,
      inicios: [...(actual?.inicios ?? []).filter((i) => i.ejercicio !== anio), ...(numero > 1 ? [{ ejercicio: anio, primerNumero: numero }] : [])],
    };
    try {
      if (actual) await api.put(`/series/${actual.id}`, datos);
      else await api.post("/series", datos);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se ha podido guardar.", "datos");
    }
    if (actual) {
      try {
        await impresos.guardar(actual.id);
      } catch (e) {
        throw new ErrorFicha(e instanceof Error ? e.message : "No se ha podido guardar el diseño de impreso.", "datos");
      }
    }
    onGuardado(actual ? "Serie guardada." : `Serie ${datos.prefijo || nombreDeDocumentos(form.tipo).toLowerCase()} creada.`);
  }

  async function estado(activa: boolean) {
    setDialogo(null);
    try {
      setActual(await api.put<Serie>(`/series/${actual!.id}`, { activa }));
      onCambio();
      toast(activa ? "Serie reactivada." : "De baja: no numera documentos.", "ok");
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }

  const datos = (
    <>
      <div className="rejilla">
        <Campo etiqueta="Documento" id="se_tipo" ancho={3} obligatorio>
          <select id="se_tipo" value={form.tipo} disabled={!!actual} onChange={(e) => set("tipo", e.target.value as TipoConSerie)}>{DOCUMENTOS_CON_SERIE.map((d) => <option key={d.tipo} value={d.tipo}>{d.nombre}</option>)}</select>
        </Campo>
        <Campo etiqueta="Prefijo" id="se_prefijo" ancho={1} obligatorio={!SIN_PREFIJO.includes(form.tipo)}><input id="se_prefijo" className="mono" maxLength={10} disabled={actual?.numerada} value={form.prefijo} onChange={(e) => set("prefijo", e.target.value.toUpperCase())} /></Campo>
        <Campo etiqueta={`Primer número de ${anio}`} id="se_primero"><input id="se_primero" type="number" min={1} step={1} className="num" value={form.primero} onChange={(e) => set("primero", e.target.value)} /></Campo>
        <Campo etiqueta="Nombre" id="se_nombre" ancho={4}><input id="se_nombre" maxLength={80} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} /></Campo>
        {actual && <CampoDisenoSerie estado={impresos} documento={actual.tipoDocumento} id="se_diseno" />}
        <fieldset className="campo ancho-6 grupo-casillas como-numera">
          <label className="casilla"><input type="checkbox" checked={form.general} disabled={actual?.general || actual?.activa === false} onChange={(e) => set("general", e.target.checked)} />Serie general, para documentos sin serie asignada</label>
          <label className="casilla"><input type="checkbox" checked={form.reinicia} onChange={(e) => set("reinicia", e.target.checked)} />Reinicio anual</label>
          <label className="casilla"><input type="checkbox" checked={form.seElige} onChange={(e) => set("seElige", e.target.checked)} />Seleccionable en los documentos</label>
        </fieldset>
      </div>
      {(form.prefijo.trim() || SIN_PREFIJO.includes(form.tipo)) && <p className="nota-campo" role="note">El próximo será el <strong className="mono">{proximo}</strong>.{actual?.numerada && " Serie con documentos: el prefijo no se puede cambiar."}</p>}
    </>
  );
  const pestanas = [
    { id: "datos", titulo: "Datos", contenido: datos },
    ...(actual ? [
      { id: "numeracion", titulo: "Numeración", contenido: <Numeracion serie={actual} gestiona={gestiona} onCambio={(s) => { setActual(s); setForm((f) => ({ ...f, primero: formulario(s, anio).primero })); onCambio(); }} /> },
      { id: "quien", titulo: "Asignada a", contenido: <QuienLaUsa serie={actual} ficha={leida} gestiona={gestiona} onCambio={() => { leer(); onCambio(); }} onPasar={() => setDialogo("pasar")} /> },
    ] : []),
  ];

  return (
    <>
      <Ficha titulo={actual ? textoSerie(actual) : "Nueva serie"} pestanas={pestanas} inicial={pestana} onGuardar={guardar} onCerrar={onCerrar} soloLectura={!gestiona}
        subtitulo={actual ? (
          <>
            <span>{nombreDeDocumentos(actual.tipoDocumento)}</span>
            {actual.general && <span className="pill ok">General</span>}
            {!actual.activa && <span className="pill err">De baja</span>}
            {actual.faltan > 0 && <span className="pill err">{actual.faltan === 1 ? "Falta un número" : `Faltan ${cantidad(actual.faltan)} números`}</span>}
          </>
        ) : undefined}
        acciones={actual && gestiona ? (
          <>
            {actual.activa && !actual.general && <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>}
            {!actual.activa && <button type="button" className="btn small terciario" onClick={() => void estado(true)}>Reactivar</button>}
            {!actual.numerada && !actual.general && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>}
          </>
        ) : undefined} />
      {dialogo === "baja" && actual && (
        <Confirmacion titulo={`Dar de baja la serie ${actual.prefijo || actual.nombre}`} textoAceptar="Dar de baja" onAceptar={() => estado(false)} onCancelar={() => setDialogo(null)}>La serie no estará disponible hasta reactivarla. Los documentos emitidos no cambian.</Confirmacion>
      )}
      {dialogo === "eliminar" && actual && (
        <Confirmacion titulo={`Eliminar la serie ${actual.prefijo || actual.nombre}`} textoAceptar="Eliminar" onAceptar={async () => { await api.del(`/series/${actual.id}`); onGuardado("Serie eliminada."); }} onCancelar={() => setDialogo(null)}>Serie sin documentos: se elimina definitivamente.</Confirmacion>
      )}
      {dialogo === "pasar" && actual && <PasarA serie={actual} onCerrar={() => setDialogo(null)} onHecho={(cuantos) => { setDialogo(null); leer(); onCambio(); toast(cuantos === 1 ? "1 traspasado." : `${cuantos} traspasados.`, "ok"); }} />}
    </>
  );
}

/** «FA2026/000012» → 12 */
const enNumero = (completo: string) => Number(/\d+$/.exec(completo)?.[0] ?? 0);

/** Sus números año por año: del primero al último, los que faltan, los repetidos y los que llevan una fecha desordenada. */
function Numeracion({ serie, gestiona, onCambio }: { serie: Serie; gestiona: boolean; onCambio: (serie: Serie) => void }) {
  const toast = useToast();
  const [anios, setAnios] = useState<EjercicioDeSerie[] | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<EjercicioDeSerie[]>(`/series/${serie.id}/numeracion`).then((l) => setAnios(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message)), [serie.id]);
  useEffect(() => void leer(), [leer]);
  /** Los de antes de un número no faltan: ese año empezó por él. */
  async function empezo(ejercicio: number, primerNumero: number) {
    try {
      onCambio(await api.put<Serie>(`/series/${serie.id}`, { inicios: [...serie.inicios.filter((i) => i.ejercicio !== ejercicio), { ejercicio, primerNumero }] }));
      await leer();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }
  if (!anios) return error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
  if (anios.length === 0) return <p className="vacio-ficha">Sin documentos.</p>;
  const conAlgo = anios.filter((a) => a.faltan > 0 || a.repetidos.length > 0 || a.totalDesordenados > 0);
  return (
    <>
      <table className="tabla-ficha" aria-label="Numeración por ejercicio">
        <thead><tr><th>Año</th><th>Del</th><th>Al</th><th className="num">Documentos</th><th>Fechas</th><th className="num">Pendientes</th></tr></thead>
        <tbody>
          {anios.map((a) => (
            <tr key={a.ejercicio}>
              <td data-titulo="Año"><strong>{a.ejercicio}</strong></td><td data-titulo="Del" className="mono">{a.primero}</td><td data-titulo="Al" className="mono">{a.ultimo}</td>
              <td data-titulo="Documentos" className="num">{cantidad(a.documentos)}</td><td data-titulo="Fechas">{fecha(a.primeraFecha)} a {fecha(a.ultimaFecha)}</td>
              <td data-titulo="Pendientes" className={`num${a.faltan > 0 ? " mal" : ""}`}>{a.faltan > 0 ? cantidad(a.faltan) : "Ninguno"}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {conAlgo.map((a) => (
        <section key={a.ejercicio} aria-label={`Revisión de ${a.ejercicio}`}>
          {a.huecos.length > 0 && (
            <>
              <h3 className="seccion-ficha">Números sin documento de {a.ejercicio}</h3>
              <ul className="lista-numeros">{a.huecos.map((h) => <li key={h.desde} className="mono">{h.cuantos === 1 ? h.desde : `${h.desde} a ${h.hasta}`}</li>)}</ul>
              {gestiona && enNumero(a.huecos[0].hasta) + 1 === enNumero(a.primero) && (
                <p><button type="button" className="btn small secondary" onClick={() => void empezo(a.ejercicio, enNumero(a.primero))}>{`En ${a.ejercicio} la numeración empezó en el ${a.primero}`}</button></p>
              )}
            </>
          )}
          {a.repetidos.length > 0 && (
            <>
              <h3 className="seccion-ficha">Números duplicados de {a.ejercicio}</h3>
              <ul className="lista-numeros">{a.repetidos.map((n) => <li key={n} className="mono">{n}</li>)}</ul>
            </>
          )}
          {a.totalDesordenados > 0 && (
            <>
              <h3 className="seccion-ficha">Con fecha anterior a la de un número más bajo, en {a.ejercicio}</h3>
              <table className="tabla-ficha" aria-label={`Fechas no correlativas de ${a.ejercicio}`}>
                <thead><tr><th>Número</th><th>Fecha</th><th>Número anterior</th><th>Fecha del anterior</th></tr></thead>
                <tbody>
                  {a.desordenados.map((d) => (
                    <tr key={d.numero}><td data-titulo="Número" className="mono">{d.numero}</td><td data-titulo="Fecha">{fecha(d.fecha)}</td><td data-titulo="Número anterior" className="mono">{d.anterior}</td><td data-titulo="Fecha del anterior">{fecha(d.fechaAnterior)}</td></tr>
                  ))}
                </tbody>
              </table>
              {a.totalDesordenados > a.desordenados.length && <p className="nota-campo">Y otros {cantidad(a.totalDesordenados - a.desordenados.length)}.</p>}
            </>
          )}
        </section>
      ))}
    </>
  );
}

const NOMBRE_AMBITO: Record<AmbitoSerie, string> = { Empresa: "Empresa", Cliente: "Cliente", Proveedor: "Proveedor", Centro: "Centro de coste" };
const buscarProveedores = (texto: string) => api.get<{ elementos: Proveedor[] }>(`/proveedores/buscar?texto=${encodeURIComponent(texto)}&tamanoPagina=12`).then((p) => p?.elementos ?? []);

/** Los clientes, proveedores y centros que numeran con ella, y las cajas y facturas periódicas que la tienen puesta. */
function QuienLaUsa({ serie, ficha, gestiona, onCambio, onPasar }: { serie: Serie; ficha: FichaDeSerie | null; gestiona: boolean; onCambio: () => void; onPasar: () => void }) {
  const toast = useToast();
  const centros = useCentrosCoste();
  const ambitos = ambitosDe(serie.tipoDocumento).filter((a) => a !== "Centro" || centros.length > 0);
  const [ambito, setAmbito] = useState<AmbitoSerie | "">("");
  const elegido = ambito && ambitos.includes(ambito) ? ambito : ambitos[0];
  if (!ficha) return <p className="vacio-ficha">Cargando…</p>;
  const { asignadas, usos } = ficha;

  async function hacer(que: () => Promise<unknown>, mensaje: string) {
    try {
      await que();
      toast(mensaje, "ok");
      onCambio();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }
  const poner = (terceroId: string, nombre: string) => hacer(() => api.put("/series/asignaciones", { tipoDocumento: serie.tipoDocumento, ambito: elegido, terceroId, prefijo: serie.prefijo }), `Los documentos de ${nombre} usarán esta serie.`);
  const nombreDe = (a: AsignacionSerie) => (a.ambito === "Cliente" ? <Enlace a={`/clientes/${a.terceroId}?pestana=empresa`}>{a.nombre ?? "Eliminado"}</Enlace> : a.ambito === "Proveedor" ? <Enlace a={`/proveedores/${a.terceroId}?pestana=empresa`}>{a.nombre ?? "Eliminado"}</Enlace> : a.nombre ?? "Eliminado");

  return (
    <>
      {serie.general && <p className="nota-campo" role="note">Serie general, para documentos sin serie asignada.</p>}
      {asignadas.length > 0 && (
        <table className="tabla-ficha" aria-label="Titulares">
          <thead><tr><th>Ámbito</th><th>Titular</th><th aria-label="Acciones" /></tr></thead>
          <tbody>
            {asignadas.map((a) => (
              <tr key={a.id}>
                <td data-titulo="Ámbito">{NOMBRE_AMBITO[a.ambito]}</td><td data-titulo="Titular">{nombreDe(a)}</td>
                <td className="acciones-fila">{gestiona && <button type="button" className="btn small ghost" aria-label={`Quitar a ${a.nombre ?? "tercero eliminado"}`} onClick={() => void hacer(() => api.del(`/series/asignaciones/${a.id}`), `${a.nombre ?? "La asignación"} vuelve a la serie general.`)}>Quitar</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {usos.length > 0 && (
        <table className="tabla-ficha" aria-label="Asignaciones">
          <thead><tr><th>Asignaciones</th><th>Nombre</th></tr></thead>
          <tbody>{usos.map((u, i) => <tr key={i}><td data-titulo="Asignaciones">{u.que}</td><td data-titulo="Nombre">{u.nombre}</td></tr>)}</tbody>
        </table>
      )}
      {asignadas.length + usos.length === 0 && !serie.general && <p className="vacio-ficha">Sin asignaciones{serie.seElige ? ": solo disponible por selección en el documento." : "."}</p>}
      {gestiona && serie.activa && elegido && (
        <>
          <h3 className="seccion-ficha">Nueva asignación</h3>
          <div className="rejilla">
            {ambitos.length > 1 && (
              <Campo etiqueta="Ámbito" id="se_ambito"><select id="se_ambito" value={elegido} onChange={(e) => setAmbito(e.target.value as AmbitoSerie)}>{ambitos.map((a) => <option key={a} value={a}>{NOMBRE_AMBITO[a]}</option>)}</select></Campo>
            )}
            <Campo etiqueta={NOMBRE_AMBITO[elegido]} id="se_quien" ancho={4}>
              {elegido === "Cliente" ? <BuscadorCliente key={asignadas.length} id="se_quien" onElegir={(c) => void poner(c.id, c.nombre)} />
                : elegido === "Proveedor" ? <Buscador key={asignadas.length} id="se_quien" buscar={buscarProveedores} etiqueta="Proveedores encontrados" nada="Sin resultados." onElegir={(p) => void poner(p.id, p.nombre)} fila={(p) => <><span className="mono">{p.codigo}</span> {p.nombre}</>} />
                  : (
                    <select id="se_quien" value="" onChange={(e) => { const c = centros.find((x) => x.id === e.target.value); if (c) void poner(c.id, c.nombre); }}>
                      <option value="">Selecciona el centro</option>
                      {centros.filter((c) => !asignadas.some((a) => a.terceroId === c.id)).map((c) => <option key={c.id} value={c.id}>{textoCentro(c)}</option>)}
                    </select>
                  )}
            </Campo>
          </div>
        </>
      )}
      {gestiona && asignadas.length > 0 && <p><button type="button" className="btn small secondary" onClick={onPasar}>Cambiar de serie</button></p>}
    </>
  );
}

/** Pasa a otra serie a todos los que numeran con esta. */
function PasarA({ serie, onCerrar, onHecho }: { serie: Serie; onCerrar: () => void; onHecho: (cuantos: number) => void }) {
  const [todas, setTodas] = useState<Serie[]>([]);
  const [destino, setDestino] = useState("");
  const activas = useSeriesActivas().filter((s) => s.tipoDocumento === serie.tipoDocumento && s.prefijo !== serie.prefijo);
  useEffect(() => { api.get<Serie[]>("/series").then((l) => setTodas(Array.isArray(l) ? l : [])).catch(() => undefined); }, []);
  async function pasar() {
    const otra = todas.find((s) => s.tipoDocumento === serie.tipoDocumento && s.prefijo === destino);
    if (!otra || !destino) throw new Error("Selecciona la serie de destino.");
    onHecho((await api.post<{ cuantos: number }>(`/series/${serie.id}/pasar`, { serieId: otra.id }))?.cuantos ?? 0);
  }
  return (
    <Modal titulo={`Cambiar la serie de los de ${serie.prefijo || serie.nombre}`} textoGuardar="Pasarlos" onGuardar={pasar} onCerrar={onCerrar}>
      <p>Los documentos nuevos usarán la otra serie. Los emitidos no cambian.</p>
      <Campo etiqueta="Serie" id="se_destino"><SelectorSerie id="se_destino" series={activas} valor={destino} onCambio={setDestino} vacio="Selecciona una serie" /></Campo>
    </Modal>
  );
}
