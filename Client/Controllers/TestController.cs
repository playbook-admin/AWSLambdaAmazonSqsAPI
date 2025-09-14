using Microsoft.AspNetCore.Mvc;
using System;

namespace Client.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TestController : ControllerBase
    {
        [HttpGet]
        public IActionResult Get()
        {
            return Ok(new
            {
                status = "Lambda is running",
                time = DateTime.UtcNow,
                environment = Environment.GetEnvironmentVariable("AWS_EXECUTION_ENV"),
                hasRdsPassword = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RDS_PASSWORD"))
            });
        }

        [HttpGet("html")]
        public ContentResult Html()
        {
            return Content(@"
                <html>
                <head><title>Car API Test</title></head>
                <body>
                    <h1>Car API Lambda Test</h1>
                    <button onclick='testApi()'>Test GetAllCars API</button>
                    <button onclick='testHealth()'>Test Health</button>
                    <pre id='result'></pre>
                    <script>
                        async function testApi() {
                            try {
                                const response = await fetch('/api/carapi/getallcars');
                                const data = await response.json();
                                document.getElementById('result').innerText = JSON.stringify(data, null, 2);
                            } catch(err) {
                                document.getElementById('result').innerText = 'Error: ' + err;
                            }
                        }
                        async function testHealth() {
                            try {
                                const response = await fetch('/api/test');
                                const data = await response.json();
                                document.getElementById('result').innerText = JSON.stringify(data, null, 2);
                            } catch(err) {
                                document.getElementById('result').innerText = 'Error: ' + err;
                            }
                        }
                    </script>
                </body>
                </html>
            ", "text/html");
        }
    }
}