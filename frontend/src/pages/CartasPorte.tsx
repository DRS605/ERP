import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { consultaDocumentos, descargarCarta, documentosDe, documentosDeConsulta, type CartaPorte, type CartaPorteResumen } from "../lib/cartasPorte";
import { FichaCartaPorte } from "./FichaCartaPorte";
import { EntregasSinCarta } from "../components/EntregasSinCarta";

type Filtro = "todas" | "pendientes" | "deca" | "anuladas";

/** Lo que se dice del documento de control de cada carta. */
const control = (c: CartaPorteResumen) =>
  c.estado === "Anulada" ? "Anulada"
    : c.estadoDeca === "Emitido" ? "DeCA emitido"
      : c.datosPendientes ? "Con datos pendientes"
        : c.estadoDeca === "Pendiente" ? "Sin DeCA"
          : "Completo";

const FILTROS: { valor: Filtro; nombre: string; cumple: (c: CartaPorteResumen) => boolean }[] = [
  { valor: "todas", nombre: "Todas", cumple: () => true },
  { valor: "pendientes", nombre: "Con datos pendientes", cumple: (c) => c.estado === "Emitida" && c.datosPendientes > 0 },
  { valor: "deca", nombre: "Sin DeCA", cumple: (c) => c.estadoDeca === "Pendiente" },
  { valor: "anuladas", nombre: "Anuladas", cumple: (c) => c.estado === "Anulada" },
];

const distintos = (textos: (string | null)[]) => [...new Set(textos.filter((t): t is string => !!t))];
const aResumen = (c: CartaPorte): CartaPorteResumen => ({
  ...c, datosPendientes: c.datosPendientes.length, llevaAdr: c.envios.some((e) => e.lineas.some((l) => l.adr !== null && l.adr.regimen !== "Exento")),
  destinatarios: distintos(c.envios.map((e) => e.destinatarioNombre)), destinos: distintos(c.envios.map((e) => e.lugarDestino)),
  documentos: distintos(c.envios.map((e) => e.albaranNumero ?? e.facturaNumero)), envios: c.envios.length,
});

/** El primero y cuántos hay más; todos, al pasar por encima. */
const varios = (textos: string[], clase?: string) => (textos.length === 0 ? "—" : (
  <span className={clase} title={textos.length > 1 || clase ? textos.join("\n") : undefined}>{textos[0]}{textos.length > 1 && <span className="dato-menor">y {textos.length - 1} más</span>}</span>
));

const matriculas = (c: CartaPorteResumen) => [c.matricula, c.matriculaRemolque].filter(Boolean).join(" / ");

/**
 * Cartas de porte (documento de control del transporte): número, fechas, destinatario y destino, transportista,
 * matrículas, bultos y peso, y si al documento de control le falta algún dato para circular o emitirlo (DeCA).
 */
export function CartasPorte() {
  const toast = useToast();
  const [cartas, setCartas] = useState<CartaPorteResumen[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [filtro, setFiltro] = useState<Filtro>("todas");
  const [eligiendo, setEligiendo] = useState(false);

  const cargar = useCallback(() => {
    api.get<CartaPorteResumen[]>("/cartas-porte").then((r) => setCartas(r ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  // La ficha se abre a página completa con su dirección (/cartas-porte/{id}, /cartas-porte/nuevo) y trae la carta entera.
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(cartas, {
    cargar: (id) => api.get<CartaPorte>(`/cartas-porte/${id}`).then((c) => (c ? aResumen(c) : null)),
    alFallar: (m) => toast(m, "err"),
  });

  const visibles = useMemo(() => {
    const cumple = FILTROS.find((f) => f.valor === filtro)!.cumple;
    return (cartas ?? []).filter(cumple);
  }, [cartas, filtro]);
  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((c) =>
      [c.numeroCompleto, ...c.documentos, ...c.destinatarios, ...c.destinos, c.transportistaNombre, c.matricula, c.matriculaRemolque, c.conductorNombre]
        .some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [visibles, busqueda]);
  const cuantas = (f: (typeof FILTROS)[number]) => (cartas ?? []).filter(f.cumple).length;

  async function pdf(c: CartaPorteResumen) {
    try {
      await descargarCarta(c);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo generar el PDF.", "err");
    }
  }

  const columnas: Columna<CartaPorteResumen>[] = [
    {
      clave: "num",
      titulo: "Número",
      valor: (c) => c.numeroCompleto,
      render: (c) => (
        <>
          <strong className="mono">{c.numeroCompleto}</strong>
          {c.estado === "Anulada" && <span className="pill err marca-baja">Anulada</span>}
          {c.llevaAdr && <span className="pill warn marca-baja">ADR</span>}
        </>
      ),
    },
    { clave: "fecha", titulo: "Fecha", valor: (c) => c.fechaExpedicion, render: (c) => fecha(c.fechaExpedicion) },
    { clave: "carga", titulo: "Carga", soloExportar: true, valor: (c) => c.fechaCarga ?? "", render: () => null },
    { clave: "documento", titulo: "Albarán o factura", valor: (c) => c.documentos.join(", "), render: (c) => varios(c.documentos, "mono") },
    { clave: "dest", titulo: "Destinatario", valor: (c) => c.destinatarios.join(", "), render: (c) => varios(c.destinatarios) },
    { clave: "destino", titulo: "Destino", valor: (c) => c.destinos.join("; "), render: (c) => varios(c.destinos, c.destinos.length > 1 ? undefined : "dos-lineas") },
    { clave: "envios", titulo: "Envíos", soloExportar: true, numerica: true, valor: (c) => c.envios, render: () => null },
    {
      // La matrícula va debajo del transportista, y se busca y se filtra por los dos.
      clave: "transp",
      titulo: "Transportista",
      valor: (c) => [c.transportistaNombre, matriculas(c)].filter(Boolean).join(" "),
      exporta: (c) => c.transportistaNombre ?? "",
      render: (c) => (
        <>
          {c.transportistaNombre ?? (matriculas(c) ? "" : "—")}
          {matriculas(c) && <div className="mono segunda-linea">{matriculas(c)}</div>}
        </>
      ),
    },
    { clave: "matricula", titulo: "Matrícula", soloExportar: true, valor: matriculas, render: () => null },
    { clave: "bultos", titulo: "Bultos", numerica: true, valor: (c) => c.totalBultos, suma: (t) => cantidad(t), render: (c) => cantidad(c.totalBultos) },
    { clave: "peso", titulo: "Peso (kg)", numerica: true, valor: (c) => c.totalPesoKg, suma: (t) => cantidad(t), render: (c) => cantidad(c.totalPesoKg) },
    {
      clave: "control",
      titulo: "Control",
      filtro: "opciones",
      valor: control,
      render: (c) => {
        const como = control(c);
        if (como === "Anulada") return "—";
        if (como === "Con datos pendientes") return <span className="pill warn">Faltan {c.datosPendientes}</span>;
        return <span className={`pill ${como === "Sin DeCA" ? "warn" : "ok"}`}>{como}</span>;
      },
    },
    {
      clave: "pdf",
      titulo: "",
      sinOrden: true,
      sinExportar: true,
      filtro: false,
      render: (c) => (
        <button type="button" className="btn small ghost" aria-label={`PDF de la carta ${c.numeroCompleto}`}
          onClick={(e) => { e.stopPropagation(); void pdf(c); }}>PDF</button>
      ),
    },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan la anterior y la siguiente.
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/cartas-porte" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaCartaPorte
            key={ficha.apertura}
            cartaId={ficha.registro?.id ?? null}
            documentos={ficha.registro ? undefined : documentosDeConsulta(ficha.consulta)}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onGuardado={(mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCambio={cargar}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Cartas de porte</h1>
            <div className="acciones-lista">
              <button className="btn small secondary" onClick={() => setEligiendo(true)}>Desde albaranes</button>
              <button className="btn small" onClick={() => abrir(null)}>+ Nueva carta de porte</button>
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <div className="segmentado" role="group" aria-label="Estado de la carta de porte">
              {FILTROS.map((f) => (
                <button key={f.valor} type="button" className={filtro === f.valor ? "activo" : ""} aria-pressed={filtro === f.valor} onClick={() => setFiltro(f.valor)}>
                  {f.nombre} <span className="cuenta">{cuantas(f)}</span>
                </button>
              ))}
            </div>
            <input className="buscador" type="search" aria-label="Buscar cartas de porte" placeholder="Buscar" value={busqueda}
              onChange={(e) => setBusqueda(e.target.value)} />
          </div>

          {eligiendo && (
            <EntregasSinCarta
              titulo="Albaranes sin carta de porte"
              textoAceptar="Hacer la carta"
              onCerrar={() => setEligiendo(false)}
              onElegir={(elegidas) => {
                setEligiendo(false);
                abrir(null, consultaDocumentos(documentosDe(elegidas)));
              }}
            />
          )}
          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {cartas === null && !error && <p className="muted">Cargando…</p>}

          {cartas && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["carta de porte", "cartas de porte"]}
                claveFila={(c) => c.id}
                onFila={(c) => abrir(c)}
                vacio={busqueda || filtro !== "todas" ? "Ninguna coincide con la búsqueda." : "Aún no hay cartas de porte. Haz la primera."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
