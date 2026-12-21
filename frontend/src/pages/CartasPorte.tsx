import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { descargarCarta, type CartaPorte, type CartaPorteResumen } from "../lib/cartasPorte";
import { FichaCartaPorte } from "./FichaCartaPorte";

type Filtro = "todas" | "pendientes" | "anuladas";

const FILTROS: { valor: Filtro; nombre: string; cumple: (c: CartaPorteResumen) => boolean }[] = [
  { valor: "todas", nombre: "Todas", cumple: () => true },
  { valor: "pendientes", nombre: "Con datos pendientes", cumple: (c) => c.estado === "Emitida" && c.datosPendientes > 0 },
  { valor: "anuladas", nombre: "Anuladas", cumple: (c) => c.estado === "Anulada" },
];

const aResumen = (c: CartaPorte): CartaPorteResumen => ({ ...c, datosPendientes: c.datosPendientes.length });

/**
 * Cartas de porte (documento de control del transporte): número, fechas, destinatario y destino, transportista,
 * matrículas, bultos y peso, y si al documento de control le falta algún dato para circular.
 */
export function CartasPorte() {
  const toast = useToast();
  const [cartas, setCartas] = useState<CartaPorteResumen[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [filtro, setFiltro] = useState<Filtro>("todas");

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
      [c.numeroCompleto, c.destinatarioNombre, c.lugarDestino, c.transportistaNombre, c.matricula, c.matriculaRemolque, c.conductorNombre]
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
        </>
      ),
    },
    { clave: "fecha", titulo: "Expedición", valor: (c) => c.fechaExpedicion, render: (c) => fecha(c.fechaExpedicion) },
    { clave: "carga", titulo: "Carga", valor: (c) => c.fechaCarga ?? "", render: (c) => (c.fechaCarga ? fecha(c.fechaCarga) : "—") },
    { clave: "dest", titulo: "Destinatario", valor: (c) => c.destinatarioNombre, render: (c) => c.destinatarioNombre },
    { clave: "destino", titulo: "Destino", valor: (c) => c.lugarDestino, render: (c) => c.lugarDestino || "—" },
    { clave: "transp", titulo: "Transportista", valor: (c) => c.transportistaNombre ?? "", render: (c) => c.transportistaNombre ?? "—" },
    {
      clave: "matricula",
      titulo: "Matrícula",
      valor: (c) => [c.matricula, c.matriculaRemolque].filter(Boolean).join(" / "),
      render: (c) =>
        c.matricula || c.matriculaRemolque ? <span className="mono">{[c.matricula, c.matriculaRemolque].filter(Boolean).join(" / ")}</span> : "—",
    },
    { clave: "bultos", titulo: "Bultos", numerica: true, valor: (c) => c.totalBultos, suma: (t) => cantidad(t), render: (c) => cantidad(c.totalBultos) },
    { clave: "peso", titulo: "Peso (kg)", numerica: true, valor: (c) => c.totalPesoKg, suma: (t) => cantidad(t), render: (c) => cantidad(c.totalPesoKg) },
    {
      clave: "control",
      titulo: "Documento de control",
      filtro: "opciones",
      valor: (c) => (c.estado === "Anulada" ? "Anulada" : c.datosPendientes ? "Con datos pendientes" : "Completo"),
      render: (c) =>
        c.estado === "Anulada" ? (
          "—"
        ) : c.datosPendientes ? (
          <span className="pill warn">Faltan {c.datosPendientes}</span>
        ) : (
          <span className="pill ok">Completo</span>
        ),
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
              <div className="segmentado" role="group" aria-label="Estado de la carta de porte">
                {FILTROS.map((f) => (
                  <button key={f.valor} type="button" className={filtro === f.valor ? "activo" : ""} aria-pressed={filtro === f.valor} onClick={() => setFiltro(f.valor)}>
                    {f.nombre} <span className="cuenta">{cuantas(f)}</span>
                  </button>
                ))}
              </div>
              <input className="buscador" type="search" aria-label="Buscar cartas de porte" placeholder="Buscar" value={busqueda}
                onChange={(e) => setBusqueda(e.target.value)} />
              <button className="btn small" onClick={() => abrir(null)}>+ Nueva carta de porte</button>
            </div>
          </div>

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
