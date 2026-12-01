using DwarfSimulator.Player.Interactor;
using NUnit.Framework;
using UnityEngine;

namespace DwarfSimulator.Tests
{
    public class DraggableTests
    {
        [Test]
        public void DriveAcceleratesTowardTargetWithinLimits()
        {
            Vector3 change = Draggable.DriveVelocityChange(new Vector3(0f, 5f, 2f), Vector3.zero, 6f, 2f, 10f, 0.02f);

            Assert.AreEqual(0f, change.y, 0.0001f);
            Assert.Greater(change.z, 0f);
            Assert.AreEqual(0.2f, change.magnitude, 0.0001f);
        }

        [Test]
        public void DriveNeverAsksForMoreThanMaxSpeed()
        {
            Vector3 velocity = Vector3.zero;
            for (int i = 0; i < 500; i++)
                velocity += Draggable.DriveVelocityChange(new Vector3(10f, 0f, 0f), velocity, 6f, 2f, 10f, 0.02f);

            Assert.AreEqual(2f, velocity.magnitude, 0.001f);
        }

        [Test]
        public void DriveBrakesWhenTargetIsReached()
        {
            Vector3 velocity = new Vector3(1.5f, 0f, 0f);
            for (int i = 0; i < 200; i++)
                velocity += Draggable.DriveVelocityChange(Vector3.zero, velocity, 6f, 2f, 10f, 0.02f);

            Assert.AreEqual(0f, velocity.magnitude, 0.001f);
        }

        [Test]
        public void DriveIgnoresVerticalVelocity()
        {
            Vector3 change = Draggable.DriveVelocityChange(Vector3.zero, new Vector3(0f, -9f, 0f), 6f, 2f, 10f, 0.02f);

            Assert.AreEqual(Vector3.zero, change);
        }
    }
}
