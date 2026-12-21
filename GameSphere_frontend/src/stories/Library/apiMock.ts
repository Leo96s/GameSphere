import api from '@/services/api';

export type Answer = { status?: number; data?: unknown };
export type Request = { method: string; url: string; body: any; params: any };
export type Routes = Record<string, Answer | ((request: Request) => Answer | Promise<Answer>)>;
export const requests: Request[] = [];

/** Answers the API calls of a story. A missing route behaves like a server error. */
export const answerWith = (routes: Routes) => {
  requests.length = 0;
  api.defaults.adapter = async (config) => {
    const isForm = config.data instanceof FormData;
    const request = { method: config.method!, url: config.url!, params: config.params, body: config.data && !isForm ? JSON.parse(config.data) : config.data };
    requests.push(request);
    const route = routes[`${request.method} ${request.url}`];
    const { status = 200, data } = (typeof route === 'function' ? await route(request) : route) ?? { status: 500 };
    const response = { status, data, statusText: '', headers: {}, config };
    if (status >= 400) throw Object.assign(new Error('failed'), { response });
    return response as any;
  };
};
