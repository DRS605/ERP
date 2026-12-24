// El puesto de venta (TPV): se buscan o se leen los artículos, se cobra y se da un ticket o una factura.
import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as TeclaReact } from "react";
import { CajaCerrada, LaCaja } from "../components/CajaDelPuesto";
import { CobrarTicket, type VentaHecha } from "../components/CobrarTicket";
import { ApunteDeCaja } from "../components/DialogosCaja";
import { ElegirCliente } from "../components/ElegirCliente";
import { Campo } from "../components/Ficha";
import { hayLectorDeCamara, LectorCamara } from "../components/LectorCamara";
import { LineaDeTicket } from "../components/LineaDeTicket";
import { Modal } from "../components/Modal";
import { CobradoHoy, TicketsAMedias, UltimasVentas } from "../components/TicketsMostrador";
import { cajaDelPuesto, cajasEnUso, guardarCajaDelPuesto, leerCajaDelPuesto, useCajas } from "../lib/cajas";
import { api } from "../lib/cliente";
import { leerCodigo } from "../lib/codigosBarras";
import { cantidad, eur, tantoPorCiento } from "../lib/format";
import { imprimirRollo } from "../lib/imprimirRollo";
import { useImpuestos } from "../lib/impuestos";
import {
  anadirArticulo, anadirConcepto, cambiarLinea, cuerpoTicket, deAparcado, descuentoEnTodo, guardarImprimir, guardarTicket, leerImprimir, leerTicket, ticketVacio,
  type ArticuloMostrador, type OpcionesMostrador, type Ticket, type TicketAparcado, type TicketPrevisto,
} from "../lib/mostrador";
import { usePrevisto } from "../lib/previsto";
import { redondear } from "../lib/redondeo";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface FamiliaArbol { id: string; nombre: string; activo: boolean; hijos: FamiliaArbol[] }
type Dialogo = "cobrar" | "aparcar" | "medias" | "ultimas" | "hoy" | "descuento" | "concepto" | "caja" | "sacar" | null;

const OPCIONES: OpcionesMostrador = { metodos: ["Efectivo", "Tarjeta", "Bizum", "Transferencia", "Cheque"], cobrosMaximos: 10, maximoTicket: 3000 };
/** Parece un código y no un nombre: sin espacios y con alguna cifra. */
const pareceCodigo = (t: string) => /^\S*\d\S*$/.test(t);
/** Con ratón se vuelve siempre al buscador, para el lector de códigos; en una pantalla táctil saldría el teclado. */
const conRaton = () => typeof window.matchMedia !== "function" || !window.matchMedia("(pointer: coarse)").matches;

export function Mostrador({ onSalir }: { onSalir?: () => void }) {
  const toast = useToast();
  const empresaId = sesion.empresa?.id ?? "";
  const [ticket, setTicket] = useState<Ticket>(() => leerTicket(empresaId));
  const [todas, setOpciones] = useState(OPCIONES);
  const { cajas, leer: leerCajas } = useCajas();
  const [elegida, setElegida] = useState(() => leerCajaDelPuesto(empresaId));
  const [familias, setFamilias] = useState<FamiliaArbol[]>([]);
  const [familia, setFamilia] = useState<string[]>([]);
  const [texto, setTexto] = useState("");
  const [articulos, setArticulos] = useState<ArticuloMostrador[] | null>(null);
  const [errorArticulos, setErrorArticulos] = useState("");
  const [dialogo, setDialogo] = useState<Dialogo>(null);
  const [editada, setEditada] = useState<string | null>(null);
  const [buscaCliente, setBuscaCliente] = useState(false);
  const [camara, setCamara] = useState(false);
  const [aMedias, setAMedias] = useState(0);
  const [hecha, setHecha] = useState<VentaHecha | null>(null);
  const [imprimir, setImprimir] = useState(leerImprimir);
  const { impuestos, general } = useImpuestos();
  const buscador = useRef<HTMLInputElement>(null);
  const zona = useRef<HTMLDivElement>(null);

  // Si la empresa lleva cajas, se cobra en la de este puesto y tiene que estar abierta. Quien no cobra, vende sin ninguna.
  const conCajas = sesion.tienePermiso("cobro.registrar") && cajasEnUso(cajas ?? []).length > 0;
  const caja = conCajas ? cajaDelPuesto(cajas ?? [], elegida) : null;
  const abierta = caja?.turno ? caja : null;
  const cerrada = conCajas && !abierta;
  const cajaId = abierta?.id;
  const almacenId = abierta?.almacenId ?? undefined;
  const listo = cajas !== null && !cerrada;
  const opciones = useMemo(() => (abierta?.metodos.length ? { ...todas, metodos: todas.metodos.filter((m) => abierta.metodos.includes(m)) } : todas), [todas, abierta]);

  const cambiar = useCallback((hacer: (t: Ticket) => Ticket) => { setTicket(hacer); setHecha(null); }, []);
  const alBuscador = useCallback(() => { if (conRaton()) buscador.current?.focus(); }, []);
  useEffect(() => guardarTicket(empresaId, ticket), [empresaId, ticket]);
  useEffect(() => {
    api.get<OpcionesMostrador>("/tickets/opciones").then((o) => { if (Array.isArray(o?.metodos)) setOpciones(o); }).catch(() => undefined);
    api.get<FamiliaArbol[]>("/familias/arbol").then((f) => setFamilias((Array.isArray(f) ? f : []).filter((x) => x.activo))).catch(() => undefined);
    api.get<TicketAparcado[]>("/tickets/aparcados").then((l) => setAMedias(Array.isArray(l) ? l.length : 0)).catch(() => undefined);
  }, []);

  const clienteId = ticket.cliente?.id;
  const familiaId = familia[familia.length - 1];
  const buscado = texto.trim();
  // Lo que se ha buscado por última vez: una respuesta que llega tarde no pisa a la buena.
  const pedido = useRef(0);
  const cargarArticulos = useCallback(() => {
    const consulta = new URLSearchParams();
    if (buscado) consulta.set("texto", buscado);
    if (familiaId) consulta.set("familiaId", familiaId);
    if (clienteId) consulta.set("clienteId", clienteId);
    if (almacenId) consulta.set("almacenId", almacenId);
    const n = ++pedido.current;
    return api.get<ArticuloMostrador[]>(`/tickets/articulos${consulta.toString() && `?${consulta}`}`)
      .then((l) => { if (n === pedido.current) { setArticulos(Array.isArray(l) ? l : []); setErrorArticulos(""); } })
      .catch((e: Error) => { if (n === pedido.current) setErrorArticulos(e.message); });
  }, [buscado, familiaId, clienteId, almacenId]);
  useEffect(() => {
    if (!listo) return;
    const espera = setTimeout(() => void cargarArticulos(), buscado ? 200 : 0);
    return () => clearTimeout(espera);
  }, [cargarArticulos, buscado, listo]);

  const cuerpo = useMemo(() => (ticket.lineas.length > 0 && listo ? cuerpoTicket(ticket, cajaId) : null), [ticket, listo, cajaId]);
  const { prevista, error, codigo: porQue, alDia, repetir } = usePrevisto<TicketPrevisto>("/tickets/prever", cuerpo, (p) => Array.isArray(p?.lineas));
  // La ha cerrado alguien desde otro sitio.
  useEffect(() => { if (porQue?.startsWith("caja.")) void leerCajas(); }, [porQue, leerCajas]);
  // Cada línea con lo suyo, solo mientras lo calculado es de lo que hay escrito.
  const suya = (i: number) => (alDia && prevista?.lineas.length === ticket.lineas.length ? prevista.lineas[i] : null);
  const fijas = new Set(ticket.lineas.filter((_, i) => suya(i)?.precioFijo).map((l) => l.clave));
  const unidades = redondear(ticket.lineas.reduce((s, l) => s + l.cantidad, 0), 3);

  const poner = (articulo: { id: string; nombre: string }, cuantas = 1) => { cambiar((t) => anadirArticulo(t, articulo, cuantas)); alBuscador(); };

  /** Añade el artículo de un código con las unidades que lleve: una caja de 6 añade 6. */
  async function leer(codigo: string): Promise<boolean> {
    try {
      const l = await leerCodigo(codigo, "Venta", clienteId);
      poner({ id: l.producto.id, nombre: l.producto.nombre }, l.cantidad || 1);
      return true;
    } catch {
      return false;
    }
  }

  async function alPulsarIntro(e: TeclaReact<HTMLInputElement>) {
    if (e.key !== "Enter" || !buscado) return;
    e.preventDefault();
    const codigo = buscado;
    // Se vacía en el acto: el lector puede mandar el siguiente sin esperar.
    if (pareceCodigo(codigo)) setTexto("");
    if (await leer(codigo)) { if (!pareceCodigo(codigo)) setTexto(""); return; }
    const unico = !pareceCodigo(codigo) && articulos?.length === 1 ? articulos[0] : null;
    if (unico) { poner(unico); setTexto(""); return; }
    if (pareceCodigo(codigo)) { setTexto((t) => t || codigo); toast(`Ningún artículo tiene el código ${codigo}.`, "err"); }
  }

  async function guardarAMedias(nombre?: string) {
    await api.post("/tickets/aparcados", {
      nombre: nombre?.trim() || null, clienteId: clienteId ?? null, conFactura: ticket.conFactura, total: prevista?.total ?? 0,
      lineas: ticket.lineas.map(({ productoId, descripcion, cantidad: c, precioConIva, descuento, codigoIva }) => ({ productoId, descripcion, cantidad: c, precioConIva, descuento, codigoIva })),
    });
    setAMedias((n) => n + 1);
    setTicket(ticketVacio());
  }

  async function seguir(aparcado: TicketAparcado) {
    // Lo que hubiera en el mostrador no se pierde: pasa a estar a medias.
    if (ticket.lineas.length > 0) {
      await guardarAMedias();
      toast("El ticket que tenías queda a medias.", "ok");
    }
    setTicket(deAparcado(aparcado));
    setHecha(null);
  }

  function alVender(venta: VentaHecha) {
    setDialogo(null);
    setTicket(ticketVacio());
    setBuscaCliente(false);
    setHecha(venta);
    if (imprimir) void imprimirRollo(venta.id).catch((e: Error) => toast(e.message, "err"));
    // Lo que queda de cada uno ha cambiado.
    void cargarArticulos();
    if (abierta) void leerCajas();
    alBuscador();
  }

  const cobrar = () => { if (ticket.lineas.length > 0) setDialogo("cobrar"); };
  const teclas = useRef<(e: KeyboardEvent) => void>(() => undefined);
  teclas.current = (e) => {
    // Solo si es la pantalla que se ve: puede haber otras pestañas de trabajo abiertas.
    if (dialogo || editada || cerrada || !zona.current || zona.current.closest("[hidden]")) return;
    if (e.key === "F2") { e.preventDefault(); cobrar(); }
    if (e.key === "F4") { e.preventDefault(); setBuscaCliente(true); }
    if (e.key === "F8" && ticket.lineas.length > 0) { e.preventDefault(); setDialogo("aparcar"); }
  };
  useEffect(() => {
    const oir = (e: KeyboardEvent) => teclas.current(e);
    window.addEventListener("keydown", oir);
    return () => window.removeEventListener("keydown", oir);
  }, []);

  const niveles = familia.reduce<FamiliaArbol[][]>((filas, id) => {
    const hijos = filas[filas.length - 1].find((f) => f.id === id)?.hijos.filter((h) => h.activo) ?? [];
    return hijos.length > 0 ? [...filas, hijos] : filas;
  }, [familias]);
  const usarOtra = (id: string | null) => { setElegida(id ?? ""); guardarCajaDelPuesto(empresaId, id ?? ""); setDialogo(null); };
  const enEdicion = editada ? ticket.lineas.findIndex((l) => l.clave === editada) : -1;

  if (cerrada) {
    return (
      <div ref={zona}>
        {onSalir && <p className="salir-caja"><button type="button" className="btn small ghost" onClick={onSalir}>Salir</button></p>}
        <CajaCerrada caja={caja} cajas={cajas ?? []} onElegir={usarOtra} onAbierta={(c) => { guardarCajaDelPuesto(empresaId, c.id); setElegida(c.id); void leerCajas(); }} />
      </div>
    );
  }

  return (
    <div className="mostrador" ref={zona}>
      <section className="mostrador-articulos" aria-label="Artículos">
        <div className="mostrador-barra">
          <input ref={buscador} type="search" className="mostrador-buscar" placeholder="Buscar" aria-label="Artículo o código de barras" autoComplete="off" autoFocus={conRaton()} value={texto}
            onChange={(e) => setTexto(e.target.value)} onKeyDown={(e) => void alPulsarIntro(e)} />
          {hayLectorDeCamara() && <button type="button" className="btn small secondary" aria-pressed={camara} onClick={() => setCamara((v) => !v)}>Cámara</button>}
          <button type="button" className="btn small secondary" onClick={() => setDialogo("concepto")}>Otro concepto</button>
          <button type="button" className="btn small secondary" onClick={() => setDialogo("ultimas")}>Últimas ventas</button>
          {abierta
            ? <button type="button" className="btn small secondary" onClick={() => setDialogo("caja")}>Caja {abierta.nombre}</button>
            : <button type="button" className="btn small secondary" onClick={() => setDialogo("hoy")}>Cobrado hoy</button>}
          {onSalir && <button type="button" className="btn small ghost" onClick={onSalir}>Salir</button>}
        </div>
        {abierta?.turno?.convieneRetirar && (
          <p className="aviso aviso-caja" role="note">Hay más de {eur(abierta.efectivoMaximo ?? 0)} en el cajón.<button type="button" className="btn small secondary" onClick={() => setDialogo("sacar")}>Sacar dinero</button></p>
        )}
        {camara && <LectorCamara onCerrar={() => setCamara(false)} onCodigo={(c) => void leer(c).then((si) => { if (!si) toast(`Ningún artículo tiene el código ${c}.`, "err"); })} />}
        {familias.length > 0 && niveles.map((fila, nivel) => (
          <div key={nivel} className="mostrador-familias" role="group" aria-label={nivel === 0 ? "Familias" : "Subfamilias"}>
            <button type="button" className={familia[nivel] ? "" : "activo"} aria-pressed={!familia[nivel]} onClick={() => setFamilia(familia.slice(0, nivel))}>{nivel === 0 ? "Más vendidos" : "Todo"}</button>
            {fila.map((f) => <button key={f.id} type="button" className={familia[nivel] === f.id ? "activo" : ""} aria-pressed={familia[nivel] === f.id} onClick={() => setFamilia([...familia.slice(0, nivel), f.id])}>{f.nombre}</button>)}
          </div>
        ))}
        <div className="mostrador-rejilla">
          {errorArticulos && <p className="aviso error" role="alert">{errorArticulos}</p>}
          {articulos?.length === 0 && !errorArticulos && <p className="vacio-ficha">{buscado ? `Ningún artículo coincide con «${buscado}».` : "No hay artículos a la venta."}</p>}
          {articulos?.map((a) => (
            <button key={a.id} type="button" className="mostrador-articulo" onClick={() => poner(a)}>
              <span className="nombre">{a.nombre}</span>
              <span className="referencia mono">{a.referencia}</span>
              <span className="precio">{eur(a.precio)}</span>
              {a.hay !== null && <span className={a.hay > 0 ? "hay" : "hay mal"}>{a.hay > 0 ? `${cantidad(a.hay)} ${a.unidad}` : "Agotado"}</span>}
            </button>
          ))}
        </div>
      </section>

      <section className="mostrador-ticket" aria-label="Ticket">
        <header>
          <h1>{ticket.conFactura ? "Factura" : "Ticket"}</h1>
          <span className="acciones">
            {ticket.lineas.length > 0 && <button type="button" className="btn small secondary" onClick={() => setDialogo("aparcar")}>Dejar a medias</button>}
            {aMedias > 0 && <button type="button" className="btn small secondary" onClick={() => setDialogo("medias")}>A medias <span className="cuenta">{aMedias}</span></button>}
          </span>
        </header>
        <div className="mostrador-cliente">
          {buscaCliente ? (
            <>
              <ElegirCliente id="mostrador-cliente" autoFocus onElegir={(c) => { cambiar((t) => ({ ...t, cliente: { id: c.id, nombre: c.nombre, nif: c.nifFiscal ?? null } })); setBuscaCliente(false); alBuscador(); }} />
              <button type="button" className="btn small ghost" onClick={() => { setBuscaCliente(false); alBuscador(); }}>Cancelar</button>
            </>
          ) : ticket.cliente ? (
            <>
              <span><strong>{ticket.cliente.nombre}</strong>{ticket.cliente.nif && <span className="dato-menor">{ticket.cliente.nif}</span>}</span>
              <button type="button" className="enlace" onClick={() => setBuscaCliente(true)}>Cambiar</button>
              <button type="button" className="enlace" onClick={() => cambiar((t) => ({ ...t, cliente: null, conFactura: false }))}>Quitar</button>
            </>
          ) : <button type="button" className="enlace" onClick={() => setBuscaCliente(true)}>Decir quién es el cliente</button>}
        </div>

        <ol className="mostrador-lineas" aria-label="Lo que lleva">
          {ticket.lineas.map((l, i) => {
            const p = suya(i);
            return (
              <li key={l.clave}>
                <button type="button" className="que" title="Cambiar la línea" onClick={() => setEditada(l.clave)}>
                  <span>{l.descripcion}</span>
                  {p && <small>{eur(p.precio)}{p.descuento > 0 && ` −${tantoPorCiento(p.descuento)}`}{p.deDonde && ` · ${p.deDonde}`}{(l.precioConIva !== null || l.descuento !== null) && l.productoId && " · a mano"}</small>}
                  {p && p.hay !== null && p.hay < l.cantidad && <small className="mal">{p.hay > 0 ? `Quedan ${cantidad(p.hay)}` : "No queda"}</small>}
                </button>
                <span className="cuantas">
                  <button type="button" aria-label={`Quitar una de ${l.descripcion}`} onClick={() => { cambiar((t) => cambiarLinea(t, l.clave, { cantidad: redondear(l.cantidad - 1, 3) })); alBuscador(); }}>−</button>
                  <span>{cantidad(l.cantidad)}</span>
                  <button type="button" aria-label={`Añadir una de ${l.descripcion}`} onClick={() => { cambiar((t) => cambiarLinea(t, l.clave, { cantidad: redondear(l.cantidad + 1, 3) })); alBuscador(); }}>+</button>
                </span>
                <span className="importe">{p ? eur(p.importe) : "…"}</span>
              </li>
            );
          })}
          {ticket.lineas.length === 0 && !hecha && <li className="vacio">Lee un código o toca un artículo.</li>}
        </ol>

        {hecha && ticket.lineas.length === 0 && (
          <div className="mostrador-hecha" role="status">
            <p>{hecha.numero} · {eur(hecha.total)}{hecha.metodos && ` · ${hecha.metodos}`}</p>
            {hecha.cambio !== null && <p className="cambio">Cambio <strong>{eur(hecha.cambio)}</strong></p>}
            {hecha.pendiente > 0 && <p>Queda a deber {eur(hecha.pendiente)}</p>}
            <button type="button" className="btn small secondary" onClick={() => void imprimirRollo(hecha.id).catch((e: Error) => toast(e.message, "err"))}>{imprimir ? "Volver a imprimir" : "Imprimir"}</button>
          </div>
        )}

        <footer>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {alDia && prevista?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
          {alDia && prevista?.necesitaFactura && !ticket.conFactura && <p className="aviso" role="note">{prevista.necesitaFactura}</p>}
          {ticket.lineas.length > 0 && prevista && (
            <dl className={alDia ? "" : "apagado"}>
              <dt>Base</dt><dd>{eur(prevista.base)}</dd>
              <dt>Impuestos</dt><dd>{eur(prevista.iva)}</dd>
              {prevista.recargo > 0 && <><dt>Recargo de equivalencia</dt><dd>{eur(prevista.recargo)}</dd></>}
              <dt className="total">Total<span className="dato-menor">{unidades === 1 ? "1 unidad" : `${cantidad(unidades)} unidades`}</span></dt><dd className="total">{eur(prevista.total)}</dd>
            </dl>
          )}
          <div className="mostrador-acciones">
            <button type="button" className="btn small secondary" disabled={ticket.lineas.length === 0} onClick={() => setDialogo("descuento")}>Descuento</button>
            <button type="button" className="btn small terciario peligro" disabled={ticket.lineas.length === 0} onClick={() => { cambiar(() => ticketVacio()); alBuscador(); }}>Vaciar</button>
            <label className="casilla"><input type="checkbox" checked={imprimir} onChange={(e) => { setImprimir(e.target.checked); guardarImprimir(e.target.checked); }} /><span>Imprimir al cobrar</span></label>
          </div>
          <button type="button" className="btn mostrador-cobrar" disabled={!alDia || !prevista} onClick={cobrar}>Cobrar {alDia && prevista && eur(prevista.total)} <kbd>F2</kbd></button>
        </footer>
      </section>

      {dialogo === "cobrar" && prevista && (
        <CobrarTicket ticket={ticket} previsto={prevista} alDia={alDia} opciones={opciones} cajaId={cajaId} onCajaCerrada={() => { setDialogo(null); void leerCajas(); }} poner={(c) => setTicket((t) => ({ ...t, ...c }))} onHecha={alVender} onHaCambiado={repetir} onCerrar={() => { setDialogo(null); alBuscador(); }} />
      )}
      {dialogo === "aparcar" && <Aparcar nombre={ticket.cliente?.nombre ?? ""} onCerrar={() => setDialogo(null)} onGuardar={async (nombre) => { await guardarAMedias(nombre); setDialogo(null); alBuscador(); }} />}
      {dialogo === "medias" && <TicketsAMedias onSeguir={seguir} onCambio={setAMedias} onCerrar={() => { setDialogo(null); alBuscador(); }} />}
      {dialogo === "ultimas" && (
        <UltimasVentas metodos={opciones.metodos} cajaId={cajaId} almacenId={almacenId} imprimir={imprimir} onCerrar={() => { setDialogo(null); alBuscador(); }}
          onDevuelto={() => { void cargarArticulos(); if (abierta) void leerCajas(); }} />
      )}
      {dialogo === "hoy" && <CobradoHoy onCerrar={() => setDialogo(null)} />}
      {dialogo === "caja" && abierta && <LaCaja caja={abierta} otras={cajasEnUso(cajas ?? []).length > 1} onCambio={() => void leerCajas()} onOtra={() => usarOtra(null)} onCerrar={() => { setDialogo(null); alBuscador(); }} />}
      {dialogo === "sacar" && abierta && <ApunteDeCaja cajaId={abierta.id} onCerrar={() => setDialogo(null)} onHecho={() => { setDialogo(null); void leerCajas(); alBuscador(); }} />}
      {dialogo === "descuento" && <Descuento fijas={fijas.size} onCerrar={() => setDialogo(null)} onGuardar={(d) => { cambiar((t) => descuentoEnTodo(t, d, fijas)); setDialogo(null); alBuscador(); }} />}
      {dialogo === "concepto" && (
        <LineaDeTicket linea={null} prevista={null} impuestos={impuestos} general={general} onCerrar={() => setDialogo(null)}
          onGuardar={(c) => { cambiar((t) => anadirConcepto(t, { ...c, precioConIva: c.precioConIva ?? 0 })); setDialogo(null); alBuscador(); }} />
      )}
      {enEdicion >= 0 && (
        <LineaDeTicket key={editada} linea={ticket.lineas[enEdicion]} prevista={suya(enEdicion)} impuestos={impuestos} general={general} onCerrar={() => setEditada(null)}
          onQuitar={() => { cambiar((t) => cambiarLinea(t, editada!, { cantidad: 0 })); setEditada(null); alBuscador(); }}
          onGuardar={(c) => { cambiar((t) => cambiarLinea(t, editada!, c)); setEditada(null); alBuscador(); }} />
      )}
    </div>
  );
}

function Aparcar({ nombre: suyo, onGuardar, onCerrar }: { nombre: string; onGuardar: (nombre: string) => Promise<void>; onCerrar: () => void }) {
  const [nombre, setNombre] = useState(suyo);
  return (
    <Modal conEscape titulo="Dejar el ticket a medias" onCerrar={onCerrar} onGuardar={() => onGuardar(nombre)}>
      <div className="rejilla">
        <Campo etiqueta="Nombre" id="mt_nombre" ancho={6}><input id="mt_nombre" autoFocus maxLength={80} value={nombre} onChange={(e) => setNombre(e.target.value)} /></Campo>
      </div>
      <p className="nota-campo" role="note">Lo puede seguir cualquiera, desde cualquier puesto. No lleva número ni saca nada del almacén.</p>
    </Modal>
  );
}

function Descuento({ fijas, onGuardar, onCerrar }: { fijas: number; onGuardar: (descuento: number | null) => void; onCerrar: () => void }) {
  const [descuento, setDescuento] = useState("");
  return (
    <Modal conEscape titulo="Descuento en todo el ticket" textoGuardar="Aplicar" onCerrar={onCerrar} onGuardar={() => {
      const d = Number(descuento);
      if (!descuento.trim() || !Number.isFinite(d) || d < 0 || d > 100) throw new Error("El descuento va de 0 a 100 %.");
      onGuardar(d);
    }}>
      <div className="rejilla">
        <Campo etiqueta="Descuento %" id="md_descuento"><input id="md_descuento" type="number" step="0.01" min="0" max="100" autoFocus value={descuento} onChange={(e) => setDescuento(e.target.value)} /></Campo>
      </div>
      <p className="nota-campo" role="note">En lugar del que tenga cada artículo en su tarifa.{fijas > 0 && ` ${fijas === 1 ? "Uno no lo admite" : `${fijas} no lo admiten`} y se queda${fijas === 1 ? "" : "n"} como está${fijas === 1 ? "" : "n"}.`}</p>
      <p><button type="button" className="enlace" onClick={() => onGuardar(null)}>Volver a los descuentos de la tarifa</button></p>
    </Modal>
  );
}
