using Xunit;
using CityDriver.Core;

namespace CityDriver.Core.Tests
{
    public class VehicleMotorTests
    {
        [Fact]
        public void Acceleration_Capped_At_MaxSpeed()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(0f);
            motor.Step(spec, 1f, 0f, 3f);
            Assert.Equal(10f, motor.Speed);
        }

        [Fact]
        public void Braking_Stops_Without_Going_Negative()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(5f);
            motor.Step(spec, -1f, 0f, 1f);
            Assert.Equal(0f, motor.Speed);
        }

        [Fact]
        public void Reverse_Capped()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(-1f);
            motor.Step(spec, -1f, 0f, 2f);
            Assert.Equal(-8f, motor.Speed);
        }

        [Fact]
        public void Coasting_Slows_To_Zero()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(2f);
            motor.Step(spec, 0f, 0f, 2f);
            Assert.Equal(0f, motor.Speed);
        }

        [Fact]
        public void Positive_Steer_Gives_Positive_Yaw_When_Moving_Forward()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(5f);
            float yaw = motor.Step(spec, 0f, 1f, 1f);
            Assert.True(yaw > 0f);
        }

        [Fact]
        public void No_Yaw_When_Stationary()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(0f);
            float yaw = motor.Step(spec, 0f, 1f, 1f);
            Assert.Equal(0f, yaw);
        }

        [Fact]
        public void Zero_Dt_Changes_Nothing()
        {
            var motor = new VehicleMotor();
            var spec = new VehicleSpec { MaxSpeed = 10f, Acceleration = 5f, Braking = 10f, Length = 4f };
            motor.Reset(5f);
            float yaw = motor.Step(spec, 1f, 1f, 0f);
            Assert.Equal(5f, motor.Speed);
            Assert.Equal(0f, yaw);
        }
    }
}
