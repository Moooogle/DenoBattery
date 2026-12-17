// Dedicated Pages address for networks where workers.dev is unavailable.
// Forward only the two public routes. The Worker owns rate limiting and credentials.
export default {
  async fetch(request, env) {
    const path = new URL(request.url).pathname;
    if (path !== "/health" && path !== "/v1/feedback") return new Response(null, {status:404});
    return env.RELAY.fetch(request);
  }
};
